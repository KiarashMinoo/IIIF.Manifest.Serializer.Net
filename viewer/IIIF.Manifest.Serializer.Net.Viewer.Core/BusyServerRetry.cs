using System.Diagnostics;
using System.Net;
using System.Net.Http;

namespace IIIF.Manifests.Serializer.Viewer;

/// <summary>
///     Waits and asks again when a server answers with 429 (Too Many Requests), and holds back all other requests to
///     that server in the meantime. Share one instance between everything that loads from the same servers.
/// </summary>
/// <remarks>
///     After each wait, only one request is sent to find out whether the server answers again. The others follow when it
///     does, and fail together with it when the retries are used up. All members are thread-safe.
/// </remarks>
public sealed class BusyServerRetry
{
    private const HttpStatusCode TooManyRequests = (HttpStatusCode)429;

    private readonly BusyServerOptions _options;
    private readonly Dictionary<string, Server> _servers = [];

    /// <summary>Creates an instance that doesn't know of any busy server.</summary>
    public BusyServerRetry(BusyServerOptions? options = null)
    {
        _options = options ?? new BusyServerOptions();
        if (_options.MaxRetries < 0) throw new ArgumentOutOfRangeException(nameof(options), "MaxRetries can't be negative.");
        if (_options.FirstDelay <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(options), "FirstDelay must be positive.");
        // Task.Delay doesn't support more on all platforms.
        if (_options.MaxDelay < _options.FirstDelay || _options.MaxDelay.TotalMilliseconds > int.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(options), "MaxDelay must be between FirstDelay and 24 days.");
    }

    /// <summary>Sends a request as soon as its server isn't known to be busy, and again while the answer is 429.</summary>
    /// <param name="url">The URL that is requested, which tells the server.</param>
    /// <param name="send">Sends the request. Called once per try, and has to create a new request message each time.</param>
    /// <param name="cancellationToken">Cancels waiting. <paramref name="send" /> has to observe it by itself.</param>
    /// <returns>The last response, which is still a 429 if the server stays busy.</returns>
    /// <exception cref="HttpRequestException">The server stays busy, and the request was held back.</exception>
    public async Task<HttpResponseMessage> SendAsync(string url, Func<Task<HttpResponseMessage>> send, CancellationToken cancellationToken = default)
    {
        if (url is null) throw new ArgumentNullException(nameof(url));
        if (send is null) throw new ArgumentNullException(nameof(send));
        if (_options.MaxRetries == 0) return await send().ConfigureAwait(false);

        var server = GetServer(url);
        var giveUps = server.GiveUps;
        var tries = 0;
        while (true)
        {
            HttpResponseMessage response;
            if (server.IsBusy)
            {
                // One request at a time waits and then tries; if it is canceled, the next one takes its place.
                await server.Gate.WaitAsync(cancellationToken).ConfigureAwait(false);
                try
                {
                    while (server.IsBusy && server.GetRemainingWait() is var wait && wait > TimeSpan.Zero)
                    {
                        if (server.GiveUps != giveUps || wait > _options.MaxDelay) throw CreateException(url, wait);

                        // Rounded up, since timers only know milliseconds.
                        await Task.Delay((int)Math.Ceiling(wait.TotalMilliseconds), cancellationToken).ConfigureAwait(false);
                    }

                    if (!server.IsBusy) continue;
                    if (server.GiveUps != giveUps) throw CreateException(url, TimeSpan.Zero);

                    response = await SendOnceAsync(server, send, cancellationToken).ConfigureAwait(false);
                }
                finally
                {
                    server.Gate.Release();
                }
            }
            else
            {
                response = await SendOnceAsync(server, send, cancellationToken).ConfigureAwait(false);
            }

            tries++;
            if (response.StatusCode != TooManyRequests || tries > _options.MaxRetries
                                                       || server.GiveUps != giveUps || server.GetRemainingWait() > _options.MaxDelay) return response;

            response.Dispose();
        }
    }

    private static async Task<HttpResponseMessage> SendOnceAsync(Server server, Func<Task<HttpResponseMessage>> send, CancellationToken cancellationToken)
    {
        var round = server.Round;
        HttpResponseMessage response;
        try
        {
            response = await send().ConfigureAwait(false);
        }
        catch when (!cancellationToken.IsCancellationRequested)
        {
            server.Accept(round); // another problem, which waiting doesn't solve
            throw;
        }

        if (response.StatusCode == TooManyRequests) server.Refuse(round, GetRetryAfter(response));
        else server.Accept(round);
        return response;
    }

    private static TimeSpan GetRetryAfter(HttpResponseMessage response)
    {
        var header = response.Headers.RetryAfter;
        if (header?.Delta is { } delta) return delta;

        // Compared with the server's own clock, as the one of this device may be wrong.
        return header?.Date is { } date ? date - (response.Headers.Date ?? DateTimeOffset.UtcNow) : TimeSpan.Zero;
    }

    private static HttpRequestException CreateException(string url, TimeSpan wait)
    {
        var hint = wait > TimeSpan.Zero ? $" It can be asked again in {Math.Ceiling(wait.TotalSeconds):0} s." : string.Empty;
        return new HttpRequestException($"'{url}' wasn't requested because its server is busy (429).{hint}");
    }

    private Server GetServer(string url)
    {
        var key = Uri.TryCreate(url, UriKind.Absolute, out var uri) ? uri.GetLeftPart(UriPartial.Authority) : string.Empty;
        lock (_servers)
        {
            if (!_servers.TryGetValue(key, out var server)) _servers[key] = server = new Server(_options);
            return server;
        }
    }

    private sealed class Server(BusyServerOptions options)
    {
        private readonly Stopwatch _clock = Stopwatch.StartNew(); // unlike the time of day, it never jumps
        private TimeSpan _busyUntil;
        private int _refusals;
        private int _round;
        private int _giveUps;

        /// <summary>Held by the one request that is allowed while the server is busy.</summary>
        public SemaphoreSlim Gate { get; } = new(1, 1);

        public bool IsBusy
        {
            get
            {
                lock (_clock) return _refusals > 0;
            }
        }

        /// <summary>Changes with each refusal. Requests that were sent together are refused together, which counts once.</summary>
        public int Round
        {
            get
            {
                lock (_clock) return _round;
            }
        }

        /// <summary>How often the retries were used up. Requests that were waiting then fail; later ones may try again.</summary>
        public int GiveUps
        {
            get
            {
                lock (_clock) return _giveUps;
            }
        }

        public TimeSpan GetRemainingWait()
        {
            lock (_clock) return _busyUntil - _clock.Elapsed;
        }

        public void Accept(int round)
        {
            lock (_clock)
            {
                if (round == _round) _refusals = 0;
            }
        }

        public void Refuse(int round, TimeSpan retryAfter)
        {
            lock (_clock)
            {
                var wait = retryAfter;
                if (round == _round)
                {
                    _round++;
                    _refusals++;
                    if (_refusals > options.MaxRetries) _giveUps++;
                    var delay = Math.Min(options.FirstDelay.TotalMilliseconds * Math.Pow(2, _refusals - 1), options.MaxDelay.TotalMilliseconds);
                    if (wait.TotalMilliseconds < delay) wait = TimeSpan.FromMilliseconds(delay);
                }

                var until = _clock.Elapsed + wait;
                if (until > _busyUntil) _busyUntil = until;
            }
        }
    }
}
