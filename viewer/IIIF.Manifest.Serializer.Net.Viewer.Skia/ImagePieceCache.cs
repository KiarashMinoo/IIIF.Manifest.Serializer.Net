using System.Diagnostics.CodeAnalysis;
using SkiaSharp;

namespace IIIF.Manifests.Serializer.Viewer.Skia;

/// <summary>
///     Decoded bitmaps in least-recently-used order, kept within a memory budget. Owns the bitmaps. Not
///     thread-safe.
/// </summary>
internal sealed class ImagePieceCache(long budgetInBytes)
{
    private readonly Dictionary<ImagePieceKey, LinkedListNode<Entry>> _entries = [];

    // Most recently used first.
    private readonly LinkedList<Entry> _order = [];

    public long SizeInBytes { get; private set; }

    public bool Contains(ImagePieceKey key)
    {
        return _entries.ContainsKey(key);
    }

    /// <summary>Looks up a bitmap and marks it as used.</summary>
    public bool TryGet(ImagePieceKey key, [NotNullWhen(true)] out SKImage? image)
    {
        image = null;
        if (!_entries.TryGetValue(key, out var node)) return false;

        _order.Remove(node);
        _order.AddFirst(node);
        image = node.Value.Image;
        return true;
    }

    public IEnumerable<ImagePiece> GetPieces(ImageTileSource source)
    {
        return _order.Select(x => x.Piece).Where(x => ReferenceEquals(x.Key.Source, source));
    }

    /// <summary>
    ///     Adds a bitmap and evicts the least recently used ones that don't fit the budget anymore, except
    ///     the pinned ones.
    /// </summary>
    public void Add(ImagePiece piece, SKImage image, ISet<ImagePieceKey> pinned)
    {
        if (_entries.TryGetValue(piece.Key, out var existing)) Remove(existing);

        var node = _order.AddFirst(new Entry(piece, image, image.Info.BytesSize64));
        _entries.Add(piece.Key, node);
        SizeInBytes += node.Value.Bytes;

        for (var candidate = _order.Last; candidate is not null && SizeInBytes > budgetInBytes;)
        {
            var previous = candidate.Previous;
            if (!pinned.Contains(candidate.Value.Piece.Key)) Remove(candidate);
            candidate = previous;
        }
    }

    public void Clear()
    {
        foreach (var entry in _order) entry.Image.Dispose();
        _order.Clear();
        _entries.Clear();
        SizeInBytes = 0;
    }

    private void Remove(LinkedListNode<Entry> node)
    {
        _order.Remove(node);
        _entries.Remove(node.Value.Piece.Key);
        SizeInBytes -= node.Value.Bytes;
        node.Value.Image.Dispose();
    }

    private sealed record Entry(ImagePiece Piece, SKImage Image, long Bytes);
}
