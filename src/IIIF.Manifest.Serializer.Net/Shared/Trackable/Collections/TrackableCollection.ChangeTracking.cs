using System.Runtime.CompilerServices;
using IIIF.Manifests.Serializer.ChangeTracking;
using IIIF.Manifests.Serializer.Shared.Trackable.Core;

namespace IIIF.Manifests.Serializer.Shared.Trackable.Collections;

public partial class TrackableCollection
{
    internal override bool HasChangesCore(HashSet<object> visited)
    {
        if (!visited.Add(this)) return false;

        if (_baseline?.Any(x => x.ModificationType == ModificationType.Removed) == true || IsReordered()) return true;

        foreach (var descriptor in _items)
        {
            if (IsChanged(descriptor.ModificationType)) return true;
            if (HasNestedChanges(descriptor.Value, visited)) return true;
        }

        return false;
    }

    internal override void GetChangesCore(List<IiifChangeEntry> entries, HashSet<object> visited, DateTimeOffset changedAtUtc)
    {
        if (!visited.Add(this)) return;

        for (var index = 0; index < _items.Count; index++)
        {
            var descriptor = _items[index];
            switch (descriptor.ModificationType)
            {
                case ModificationType.Added:
                    entries.Add(new IiifChangeEntry(
                        $"[{index}]",
                        IiifChangeKind.CollectionItemAdded,
                        null,
                        null,
                        descriptor.Value,
                        changedAtUtc));
                    break;
                case ModificationType.Changed:
                    entries.Add(new IiifChangeEntry(
                        $"[{index}]",
                        IiifChangeKind.Modified,
                        null,
                        descriptor.OriginalValue,
                        descriptor.Value,
                        changedAtUtc));
                    break;
                default:
                    CollectNestedChanges(descriptor.Value, $"[{index}]", entries, visited, changedAtUtc);
                    break;
            }
        }

        if (_baseline is null) return;

        for (var index = 0; index < _baseline.Count; index++)
        {
            var descriptor = _baseline[index];
            if (descriptor.ModificationType != ModificationType.Removed) continue;

            entries.Add(new IiifChangeEntry(
                $"[{index}]",
                IiifChangeKind.CollectionItemRemoved,
                null,
                descriptor.OriginalValue,
                null,
                changedAtUtc));
        }

        // One entry with both orders: which of the items "moved" is ambiguous.
        if (IsReordered())
            entries.Add(new IiifChangeEntry(
                string.Empty,
                IiifChangeKind.Modified,
                null,
                _baseline.Select(x => x.OriginalValue).ToArray(),
                _items.Select(x => x.Value).ToArray(),
                changedAtUtc));
    }

    /// <summary>
    ///     Whether the accepted items that are still here follow each other in a different order. Added and removed
    ///     items don't count, as they have entries of their own.
    /// </summary>
    private bool IsReordered()
    {
        return _baseline is not null &&
               !_baseline.Where(x => x.ModificationType != ModificationType.Removed)
                   .SequenceEqual(_items.Where(x => x.ModificationType != ModificationType.Added), DescriptorComparer.Instance);
    }

    internal override void ClearChangesCore(HashSet<object> visited)
    {
        if (!visited.Add(this)) return;

        _baseline = null;

        for (var index = 0; index < _items.Count; index++)
        {
            var descriptor = _items[index];
            ClearNestedChanges(descriptor.Value, visited);
            _items[index] = _descriptorFactory(descriptor.Value);
        }
    }

    // Descriptors are boxed structs, which compare by value otherwise.
    private sealed class DescriptorComparer : IEqualityComparer<IElementDescriptor>
    {
        internal static readonly DescriptorComparer Instance = new();

        public bool Equals(IElementDescriptor? x, IElementDescriptor? y) => ReferenceEquals(x, y);
        public int GetHashCode(IElementDescriptor obj) => RuntimeHelpers.GetHashCode(obj);
    }
}
