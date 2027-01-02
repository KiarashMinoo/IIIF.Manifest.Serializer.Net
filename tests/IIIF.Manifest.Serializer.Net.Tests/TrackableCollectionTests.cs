using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using IIIF.Manifests.Serializer.ChangeTracking;
using IIIF.Manifests.Serializer.Shared.Trackable.Collections;
using IIIF.Manifests.Serializer.Shared.Trackable.Notifications;

namespace IIIF.Manifests.Serializer.Tests;

/// <summary>
///     Direct unit tests for <see cref="TrackableCollection{T}" /> - the collection type every
///     enumerable-valued property is wrapped in by <c>TrackableObject{T}.SetElementValue</c>. Covers
///     append/remove/clear mechanics and the item-change-to-collection-event bubbling that a parent's
///     <c>SetElementValue</c> delegate wiring relies on to learn that a child already inside one of
///     its collections has changed.
/// </summary>
public class TrackableCollectionTests
{
    private sealed class NotifyingItem : INotifyPropertyChanging, INotifyPropertyChanged
    {
        public event PropertyChangingEventHandler? PropertyChanging;
        public event PropertyChangedEventHandler? PropertyChanged;

        public void ChangeValue()
        {
            PropertyChanging?.Invoke(this, new PropertyChangingEventArgs(nameof(ChangeValue)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ChangeValue)));
        }
    }

    [Fact]
    public void Add_Should_AppendItemsInOrder_WhenCollectionStartsEmpty()
    {
        ITrackableCollection<string> collection = new TrackableCollection<string>();

        collection.Add("first");
        collection.Add("second");
        collection.Add("third");

        collection.Should().Equal("first", "second", "third");
    }

    [Fact]
    public void Add_Should_RaiseCollectionChanged_WithAddedTypeAndAppendedIndex()
    {
        ITrackableCollection<string> collection = new TrackableCollection<string>();
        TrackableCollectionChangedEventArgs? raised = null;
        collection.CollectionChanged += (_, e) => raised = e;

        collection.Add("only item");

        raised.Should().NotBeNull();
        raised!.ChangeType.Should().Be(CollectionChangeType.Added);
        raised.Index.Should().Be(0);
    }

    [Fact]
    public void Indexer_Should_ReplaceTheItem_ThroughEveryInterface()
    {
        var collection = new TrackableCollection<string>(["a", "b", "c"]);

        ((IList<string>)collection)[0] = "x";
        ((System.Collections.IList)collection)[2] = "z";
        System.Collections.IList untyped = new TrackableCollection { };
        untyped.Add("a");
        untyped[0] = "y";

        collection.Should().Equal("x", "b", "z");
        untyped[0].Should().Be("y");
    }

    [Fact]
    public void Indexer_Should_TrackTheReplacementAndItsReversal()
    {
        object original = new(), replacement = new();
        var collection = new TrackableCollection<object>([new(), original]);
        IList<object> list = collection;

        list[1] = original;
        collection.HasChanges.Should().BeFalse();

        list[1] = replacement;
        collection.GetChanges().Select(x => (x.Path, x.Kind)).Should()
            .BeEquivalentTo([("[1]", IiifChangeKind.CollectionItemAdded), ("[1]", IiifChangeKind.CollectionItemRemoved)]);

        list[1] = original;
        collection.HasChanges.Should().BeFalse();
    }

    [Fact]
    public void Indexer_Should_FollowTheNewItemInsteadOfTheOldOne()
    {
        NotifyingItem old = new(), current = new();
        var collection = new TrackableCollection<NotifyingItem>([old]);
        ((IList<NotifyingItem>)collection)[0] = current;
        var changes = 0;
        collection.CollectionChanged += (_, _) => changes++;

        old.ChangeValue();
        changes.Should().Be(0);
        current.ChangeValue();
        changes.Should().Be(1);
    }

    [Fact]
    public void Indexer_Should_RejectInvalidIndicesAndTypes_AndLeaveTheItems()
    {
        var collection = new TrackableCollection<string>(["a"]);

        ((IList<string>)collection).Invoking(x => x[1] = "b").Should().Throw<ArgumentOutOfRangeException>();
        ((System.Collections.IList)collection).Invoking(x => x[0] = 5).Should().Throw<ArgumentException>();

        collection.Should().Equal("a");
    }

    [Fact]
    public void Remove_Should_RaiseCollectionChanged_WithRemovedType()
    {
        var item = new NotifyingItem();
        ITrackableCollection<NotifyingItem> collection = new TrackableCollection<NotifyingItem>([item]);
        TrackableCollectionChangedEventArgs? raised = null;
        collection.CollectionChanged += (_, e) => raised = e;

        collection.Remove(item);

        raised.Should().NotBeNull();
        raised!.ChangeType.Should().Be(CollectionChangeType.Removed);
    }

    [Fact]
    public void ItemPropertyChange_Should_RaiseCollectionChanged_WithChangedType_ForItemAlreadyInCollection()
    {
        var item = new NotifyingItem();
        var collection = new TrackableCollection<NotifyingItem>([item]);
        TrackableCollectionChangedEventArgs? raised = null;
        collection.CollectionChanged += (_, e) => raised = e;

        item.ChangeValue();

        raised.Should().NotBeNull();
        raised!.ChangeType.Should().Be(CollectionChangeType.Changed);
    }

    [Fact]
    public void ItemPropertyChange_Should_NotRaiseCollectionChanged_AfterItemIsRemoved()
    {
        var item = new NotifyingItem();
        ITrackableCollection<NotifyingItem> collection = new TrackableCollection<NotifyingItem>([item]);
        collection.Remove(item);
        var raiseCount = 0;
        collection.CollectionChanged += (_, _) => raiseCount++;

        item.ChangeValue();

        raiseCount.Should().Be(0);
    }

    [Fact]
    public void Clear_Should_EmptyCollection_WhenMultipleItemsArePresent()
    {
        IList<string> collection = new TrackableCollection<string>(["a", "b", "c"]);

        collection.Clear();

        collection.Should().BeEmpty();
    }

    [Fact]
    public void Collection_Should_ImplementIiifChangeTracking_FromItsItemDescriptors()
    {
        ITrackableCollection<string> collection = new TrackableCollection<string>(["baseline"]);
        var trackable = (IIiifChangeTrackable)collection;

        trackable.HasChanges.Should().BeFalse();

        collection.Add("added");

        trackable.HasChanges.Should().BeTrue();
        trackable.GetChanges().Should().ContainSingle(x =>
            x.Path == "[1]" &&
            x.Kind == IiifChangeKind.CollectionItemAdded &&
            (string?)x.CurrentValue == "added");
    }

    [Fact]
    public void AcceptChanges_Should_ResetCollectionDescriptors_AndKeepAcceptedState()
    {
        ITrackableCollection<string> collection = new TrackableCollection<string>(["first", "second"]);
        var trackable = (IIiifChangeTrackable)collection;
        collection.Remove("first");

        trackable.GetChanges().Should().ContainSingle(x =>
            x.Path == "[0]" && x.Kind == IiifChangeKind.CollectionItemRemoved);

        trackable.AcceptChanges();

        collection.Should().Equal("second");
        trackable.HasChanges.Should().BeFalse();
        trackable.GetChanges().Should().BeEmpty();
    }

    [Fact]
    public void Insert_Should_BeTrackedLikeAdd()
    {
        var item = new NotifyingItem();
        IList<NotifyingItem> collection = new TrackableCollection<NotifyingItem>([new NotifyingItem()]);
        var raised = new List<(CollectionChangeType, int)>();
        ((ITrackableCollection)collection).CollectionChanged += (_, e) => raised.Add((e.ChangeType, e.Index));

        collection.Insert(0, item);
        item.ChangeValue();

        collection[0].Should().BeSameAs(item);
        raised.Should().Equal((CollectionChangeType.Added, 0), (CollectionChangeType.Changed, 0));
        ((IIiifChangeTrackable)collection).GetChanges().Should().ContainSingle(x => x.Path == "[0]" && x.Kind == IiifChangeKind.CollectionItemAdded);
    }

    [Fact]
    public void Insert_Should_KeepTheOriginalIndicesOfRemovedItems()
    {
        IList<string> collection = new TrackableCollection<string>(["a", "b", "c"]);

        collection.Insert(0, "new");
        collection.Remove("c");
        collection.Remove("a");

        ((IIiifChangeTrackable)collection).GetChanges().Select(x => (x.Path, x.Kind)).Should().Equal(
            ("[0]", IiifChangeKind.CollectionItemAdded), ("[0]", IiifChangeKind.CollectionItemRemoved), ("[2]", IiifChangeKind.CollectionItemRemoved));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(3)]
    public void Insert_Should_RejectAnIndexOutsideTheCollection(int index)
    {
        IList<string> collection = new TrackableCollection<string>(["a", "b"]);

        collection.Invoking(x => x.Insert(index, "c")).Should().Throw<ArgumentOutOfRangeException>();
        collection.Should().Equal("a", "b");
    }

    [Fact]
    public void Move_Should_ReportBothOrdersInOneChange()
    {
        var collection = new TrackableCollection<string>(["a", "b", "c"]);

        collection.Move(0, 2);

        collection.Should().Equal("b", "c", "a");
        collection.HasChanges.Should().BeTrue();
        var change = collection.GetChanges().Should().ContainSingle().Subject;
        change.Kind.Should().Be(IiifChangeKind.Modified);
        change.OriginalValue.Should().BeEquivalentTo(new[] { "a", "b", "c" }, x => x.WithStrictOrdering());
        change.CurrentValue.Should().BeEquivalentTo(new[] { "b", "c", "a" }, x => x.WithStrictOrdering());

        collection.AcceptChanges();
        collection.HasChanges.Should().BeFalse();
    }

    [Fact]
    public void Move_Should_LeaveNoChange_WhenTheOrderIsBackToTheAcceptedOne()
    {
        var collection = new TrackableCollection<string>(["a", "b", "c"]);

        for (var i = 0; i < 3; i++) collection.Move(0, 2);

        collection.HasChanges.Should().BeFalse();
        collection.GetChanges().Should().BeEmpty();
    }

    [Fact]
    public void Move_Should_NotReportAnOrderChange_WhenOnlyANewItemMoves()
    {
        IList<string> collection = new TrackableCollection<string>(["a", "b"]);
        collection.Add("new");

        ((TrackableCollection<string>)collection).Move(2, 0);

        ((IIiifChangeTrackable)collection).GetChanges().Should().ContainSingle(x => x.Path == "[0]" && x.Kind == IiifChangeKind.CollectionItemAdded);
    }

    [Fact]
    public void Insert_Should_LeaveNoChange_WhenItUndoesARemoval()
    {
        IList<string> collection = new TrackableCollection<string>(["a", "b", "c"]);

        collection.RemoveAt(1);
        collection.Insert(1, "b");

        ((IIiifChangeTrackable)collection).HasChanges.Should().BeFalse();
    }
}
