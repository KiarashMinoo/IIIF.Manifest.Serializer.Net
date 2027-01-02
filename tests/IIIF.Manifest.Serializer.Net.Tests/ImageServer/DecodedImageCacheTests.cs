using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using IIIF.Manifests.Serializer.ImageServer;
using SkiaSharp;

namespace IIIF.Manifests.Serializer.Tests.ImageServer;

public sealed class DecodedImageCacheTests : IDisposable
{
    private const int ImageBytes = 10 * 10 * 4;

    private static readonly byte[] File = CreateFile();

    private readonly DecodedImageCache _cache = new(2 * ImageBytes);
    private int _decoded;

    public void Dispose()
    {
        _cache.Dispose();
    }

    [Fact]
    public async Task GetAsync_SameImageAtTheSameTime_IsDecodedOnce()
    {
        var leases = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => Get("a")));

        _decoded.Should().Be(1);
        _cache.UsedBytes.Should().Be(ImageBytes);
        leases.Should().OnlyContain(x => x.Image == leases[0].Image);
    }

    [Fact]
    public async Task GetAsync_NoMemoryLeft_WaitsUntilAnotherImageIsDone()
    {
        var a = await Get("a");
        using var b = await Get("b");
        var c = Get("c");
        await Task.Delay(50);
        c.IsCompleted.Should().BeFalse();

        a.Dispose();

        using var lease = await c.WaitAsync(TimeSpan.FromSeconds(10));
        _cache.UsedBytes.Should().Be(2 * ImageBytes);
    }

    [Fact]
    public async Task GetAsync_CanceledWhileWaiting_DoesNotBlockOthers()
    {
        var a = await Get("a");
        using var b = await Get("b");
        using var cancellation = new CancellationTokenSource();
        var c = Get("c", cancellation.Token);
        await cancellation.CancelAsync();
        await FluentActions.Awaiting(() => c).Should().ThrowAsync<OperationCanceledException>();

        a.Dispose();

        (await Get("d").WaitAsync(TimeSpan.FromSeconds(10))).Dispose();
    }

    [Fact]
    public async Task GetAsync_DamagedImage_IsTriedAgainAndUsesNoMemory()
    {
        for (var i = 1; i <= 2; i++)
        {
            await FluentActions.Awaiting(() => _cache.GetAsync("a", ImageBytes, Fail, CancellationToken.None)).Should().ThrowAsync<InvalidDataException>();
            _decoded.Should().Be(i);
            _cache.UsedBytes.Should().Be(0);
        }
    }

    [Fact]
    public async Task RemoveUnused_KeepsImagesThatAreUsed()
    {
        using var used = await Get("used");
        (await Get("unused")).Dispose();

        _cache.RemoveUnused(TimeSpan.Zero);

        _cache.UsedBytes.Should().Be(ImageBytes);
    }

    private Task<DecodedImageCache.Lease> Get(string key, CancellationToken cancellationToken = default)
    {
        return _cache.GetAsync(key, ImageBytes, Decode, cancellationToken);
    }

    private DecodedImage Decode()
    {
        Interlocked.Increment(ref _decoded);
        return DecodedImage.Decode(new MemoryStream(File), new ImageSize(10, 10), 1);
    }

    private DecodedImage Fail()
    {
        _decoded++;
        throw new InvalidDataException();
    }

    private static byte[] CreateFile()
    {
        using var bitmap = new SKBitmap(10, 10);
        using var data = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }
}
