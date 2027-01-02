namespace IIIF.Manifests.Serializer.ImageServer;

/// <summary>
///     Shares decoded images between requests, and never uses more memory than allowed: who needs more waits until others are
///     done. Images that weren't used for a while are removed.
/// </summary>
internal sealed class DecodedImageCache : IDisposable
{
    private static readonly TimeSpan IdleTime = TimeSpan.FromMinutes(1);

    private readonly Dictionary<string, Entry> _entries = [];
    private readonly Lock _lock = new();
    private readonly SemaphoreSlim _makingRoom = new(1, 1);
    private readonly long _limit;
    private readonly Timer _timer;
    private TaskCompletionSource? _memoryReleased;
    private bool _disposed;

    public DecodedImageCache(long limit)
    {
        _limit = limit;
        _timer = new Timer(_ => RemoveUnused(IdleTime), null, IdleTime, IdleTime);
    }

    internal long UsedBytes { get; private set; }

    public void Dispose()
    {
        lock (_lock) _disposed = true;
        _timer.Dispose();
        RemoveUnused(TimeSpan.Zero);
    }

    /// <summary>Gets an image, and decodes it if no other request has done so. It stays in memory until the lease is disposed.</summary>
    /// <param name="key">Identifies the image and its reduction.</param>
    /// <param name="peakBytes">The most memory that <paramref name="decode" /> needs; not more than the limit.</param>
    /// <param name="decode">Decodes the image.</param>
    /// <param name="cancellationToken">Stops waiting for memory. Decoding itself can't be stopped.</param>
    public async Task<Lease> GetAsync(string key, long peakBytes, Func<DecodedImage> decode, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(peakBytes, _limit);

        var isNew = false;
        if (Join(key) is not { } entry)
        {
            // One after the other, so that small images can't keep a large one waiting forever.
            await _makingRoom.WaitAsync(cancellationToken);
            try
            {
                if (Join(key) is { } existing)
                {
                    entry = existing;
                }
                else
                {
                    await ReserveAsync(peakBytes, cancellationToken);
                    entry = new Entry(peakBytes);
                    isNew = true;
                    lock (_lock) _entries.Add(key, entry);
                }
            }
            finally
            {
                _makingRoom.Release();
            }
        }

        if (isNew) await Task.Run(() => Decode(key, entry, decode), CancellationToken.None);
        return new Lease(this, entry, await entry.Image.Task);
    }

    /// <summary>Removes the images that nobody has used for at least this time.</summary>
    internal void RemoveUnused(TimeSpan idleTime)
    {
        lock (_lock)
        {
            foreach (var (key, entry) in _entries.Where(x => x.Value.Users == 0 && Environment.TickCount64 - x.Value.LastUsed >= idleTime.TotalMilliseconds).ToList()) Remove(key, entry);
        }
    }

    private Entry? Join(string key)
    {
        lock (_lock)
        {
            if (!_entries.TryGetValue(key, out var entry)) return null;
            entry.Users++;
            return entry;
        }
    }

    private void Decode(string key, Entry entry, Func<DecodedImage> decode)
    {
        try
        {
            var image = decode();
            lock (_lock) ChangeUsedBytes(entry, image.Bytes);
            entry.Image.SetResult(image);
        }
        catch (Exception exception)
        {
            lock (_lock)
            {
                // The next request tries again.
                _entries.Remove(key);
                ChangeUsedBytes(entry, 0);
            }

            entry.Image.SetException(exception);
        }
    }

    private async Task ReserveAsync(long bytes, CancellationToken cancellationToken)
    {
        while (true)
        {
            Task released;
            lock (_lock)
            {
                while (UsedBytes + bytes > _limit && _entries.Where(x => x.Value.Users == 0).OrderBy(x => x.Value.LastUsed).FirstOrDefault() is { Value: { } oldest } unused)
                    Remove(unused.Key, oldest);

                if (UsedBytes + bytes <= _limit)
                {
                    UsedBytes += bytes;
                    return;
                }

                _memoryReleased ??= new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                released = _memoryReleased.Task;
            }

            await released.WaitAsync(cancellationToken);
        }
    }

    private void Release(Entry entry)
    {
        lock (_lock)
        {
            entry.Users--;
            entry.LastUsed = Environment.TickCount64;
            if (_disposed && entry.Users == 0)
            {
                foreach (var (key, _) in _entries.Where(x => x.Value == entry).ToList()) Remove(key, entry);
            }

            SignalRelease();
        }
    }

    // The callers of these hold the lock.
    private void Remove(string key, Entry entry)
    {
        _entries.Remove(key);
        entry.Image.Task.Result.Dispose();
        ChangeUsedBytes(entry, 0);
    }

    private void ChangeUsedBytes(Entry entry, long bytes)
    {
        UsedBytes += bytes - entry.Bytes;
        entry.Bytes = bytes;
        SignalRelease();
    }

    private void SignalRelease()
    {
        _memoryReleased?.TrySetResult();
        _memoryReleased = null;
    }

    /// <summary>Keeps an image in memory while it is used.</summary>
    internal sealed class Lease(DecodedImageCache cache, Entry entry, DecodedImage image) : IDisposable
    {
        public DecodedImage Image { get; } = image;

        public void Dispose()
        {
            cache.Release(entry);
        }
    }

    /// <summary>An image, or the promise of one. Without users, it is always decoded.</summary>
    internal sealed class Entry(long bytes)
    {
        public TaskCompletionSource<DecodedImage> Image { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public long Bytes { get; set; } = bytes;
        public int Users { get; set; } = 1;
        public long LastUsed { get; set; }
    }
}
