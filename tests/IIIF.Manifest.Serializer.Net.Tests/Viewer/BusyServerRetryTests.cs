using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;
using IIIF.Manifests.Serializer.Viewer;
using IIIF.Manifests.Serializer.Viewer.Skia;

namespace IIIF.Manifests.Serializer.Tests.Viewer;

public class BusyServerRetryTests
{
    private const string Url = "https://busy.example.org/iiif/1/info.json";

    private static BusyServerRetry CreateRetry(int maxRetries = 3, int firstDelay = 20, int maxDelay = 5000)
    {
        return new BusyServerRetry(new BusyServerOptions
        {
            MaxRetries = maxRetries, FirstDelay = TimeSpan.FromMilliseconds(firstDelay), MaxDelay = TimeSpan.FromMilliseconds(maxDelay)
        });
    }

    private static HttpResponseMessage Busy(RetryConditionHeaderValue? retryAfter = null, DateTimeOffset? date = null)
    {
        var response = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
        response.Headers.RetryAfter = retryAfter;
        response.Headers.Date = date;
        return response;
    }

    [Fact]
    public async Task SendAsync_Should_AskAgain_UntilTheServerAnswers()
    {
        var server = new FakeServer(_ => Busy(), _ => Busy());

        using var response = await server.SendAsync(CreateRetry(), Url);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        server.Urls.Should().HaveCount(3);
    }

    [Fact]
    public async Task SendAsync_Should_WaitAsLongAsRetryAfterSays()
    {
        var server = new FakeServer(_ => Busy(new RetryConditionHeaderValue(TimeSpan.FromSeconds(1))));
        var clock = Stopwatch.StartNew();

        using var response = await server.SendAsync(CreateRetry(), Url);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        clock.Elapsed.Should().BeGreaterThanOrEqualTo(TimeSpan.FromSeconds(0.99));
    }

    [Fact]
    public async Task SendAsync_Should_ReturnTheAnswer_WhenTheRetriesAreUsedUp()
    {
        var server = new FakeServer { IsBusy = true };

        using var response = await server.SendAsync(CreateRetry(maxRetries: 2), Url);

        response.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
        server.Urls.Should().HaveCount(3);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SendAsync_Should_NotAskTooEarly_WhenTheServerWantsALongerBreak(bool asDate)
    {
        // The clock of the server is wrong, which doesn't matter for a date.
        var serverTime = new DateTimeOffset(2001, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var server = new FakeServer(_ => asDate
            ? Busy(new RetryConditionHeaderValue(serverTime.AddHours(1)), serverTime)
            : Busy(new RetryConditionHeaderValue(TimeSpan.FromHours(1))));
        var retry = CreateRetry();

        using var response = await server.SendAsync(retry, Url);
        await server.Awaiting(x => x.SendAsync(retry, Url)).Should().ThrowAsync<HttpRequestException>().WithMessage("*3600 s*");

        response.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
        server.Urls.Should().ContainSingle();
    }

    [Fact]
    public async Task SendAsync_Should_HoldBackTheSameServerOnly()
    {
        var server = new FakeServer(_ => Busy());
        var retry = CreateRetry(firstDelay: 300);

        var first = server.SendAsync(retry, Url);
        var second = server.SendAsync(retry, Url + "?second");
        using var other = await server.SendAsync(retry, "https://other.example.org/");

        server.Urls.Should().Equal(Url, "https://other.example.org/");
        first.IsCompleted.Should().BeFalse();
        foreach (var response in await Task.WhenAll(first, second)) response.StatusCode.Should().Be(HttpStatusCode.OK);
        server.Urls.Should().HaveCount(4);
    }

    [Fact]
    public async Task SendAsync_Should_AskWithOneRequestAtATime_WhileTheServerIsBusy()
    {
        var server = new FakeServer { IsBusy = true, Delay = TimeSpan.FromMilliseconds(30) };
        var retry = CreateRetry(maxRetries: 2);

        var results = await Task.WhenAll(Enumerable.Range(0, 10).Select(async i =>
        {
            try
            {
                using var response = await server.SendAsync(retry, $"{Url}?{i}");
                return response.StatusCode == HttpStatusCode.TooManyRequests;
            }
            catch (HttpRequestException)
            {
                return true;
            }
        }));

        results.Should().AllBeEquivalentTo(true);
        server.Urls.Should().HaveCount(10 + 2, "the requests that were sent together count as one try");
    }

    [Fact]
    public async Task SendAsync_Should_TryLaterRequestsOnce_AfterGivingUp()
    {
        var server = new FakeServer { IsBusy = true };
        var retry = CreateRetry(maxRetries: 1);
        (await server.SendAsync(retry, Url)).Dispose();
        (await server.SendAsync(retry, Url)).Dispose();
        server.Urls.Should().HaveCount(3);

        server.IsBusy = false;
        using var response = await server.SendAsync(retry, Url);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task SendAsync_Should_LetTheNextRequestTry_WhenTheWaitingOneIsCanceled()
    {
        var server = new FakeServer(_ => Busy());
        var retry = CreateRetry(firstDelay: 100);
        using var cancellation = new CancellationTokenSource();

        var first = server.SendAsync(retry, Url, cancellation.Token);
        var second = server.SendAsync(retry, Url + "?second");
        await cancellation.CancelAsync();

        await first.Awaiting(x => x).Should().ThrowAsync<OperationCanceledException>();
        using var response = await second;
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        server.Urls.Should().Equal(Url, Url + "?second");
    }

    [Fact]
    public async Task SendAsync_Should_NotRetry_WhenTurnedOffOrForOtherErrors()
    {
        var busy = new FakeServer { IsBusy = true };
        var missing = new FakeServer(_ => new HttpResponseMessage(HttpStatusCode.NotFound));

        (await busy.SendAsync(CreateRetry(maxRetries: 0), Url)).StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
        (await missing.SendAsync(CreateRetry(), Url)).StatusCode.Should().Be(HttpStatusCode.NotFound);

        busy.Urls.Should().ContainSingle();
        missing.Urls.Should().ContainSingle();
    }

    [Fact]
    public async Task Providers_Should_ShareWhatTheyKnow()
    {
        var server = new FakeServer(_ => Busy());
        using var client = new HttpClient(server);
        var retry = CreateRetry(firstDelay: 200);

        var info = new HttpImageInfoProvider(client, retry).GetInfoJsonAsync(Url);
        var tile = new HttpImageDataProvider(client, retry).GetImageDataAsync("https://busy.example.org/tile.jpg");
        server.Urls.Should().Equal(Url);

        (await info).Should().Be("ok");
        (await tile).Should().HaveCount(2);
    }

    [Theory]
    [InlineData(-1, 20, 5000)]
    [InlineData(3, 0, 5000)]
    [InlineData(3, 20, 10)]
    public void Constructor_Should_RejectInvalidOptions(int maxRetries, int firstDelay, int maxDelay)
    {
        FluentActions.Invoking(() => CreateRetry(maxRetries, firstDelay, maxDelay)).Should().Throw<ArgumentOutOfRangeException>();
    }

    /// <summary>Gives the listed answers first, and then 200, or 429 while it is busy.</summary>
    private sealed class FakeServer(params Func<HttpRequestMessage, HttpResponseMessage>[] answers) : HttpMessageHandler
    {
        private readonly ConcurrentQueue<Func<HttpRequestMessage, HttpResponseMessage>> _answers = new(answers);

        public ConcurrentQueue<string> Urls { get; } = new();
        public bool IsBusy { get; set; }
        public TimeSpan Delay { get; init; }

        public Task<HttpResponseMessage> SendAsync(BusyServerRetry retry, string url, CancellationToken cancellationToken = default)
        {
            return retry.SendAsync(url, () => SendAsync(new HttpRequestMessage(HttpMethod.Get, url), cancellationToken), cancellationToken);
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Urls.Enqueue(request.RequestUri!.OriginalString);
            if (Delay > TimeSpan.Zero) await Task.Delay(Delay, cancellationToken);
            if (_answers.TryDequeue(out var answer)) return answer(request);
            return IsBusy ? Busy() : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("ok") };
        }
    }
}
