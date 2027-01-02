using IIIF.Manifests.Serializer.Nodes;
using IIIF.Manifests.Serializer.Nodes.Contents.Annotation;
using IIIF.Manifests.Serializer.Properties;
using IIIF.Manifests.Serializer.Properties.MetadataProperty;
using IIIF.Manifests.Serializer.Shared;
using IIIF.Manifests.Serializer.Viewer;

namespace IIIF.Manifests.Serializer.Editor;

/// <summary>
///     Creates the commands for an <see cref="EditHistory" />. For ranges, use a <see cref="RangeTree" /> with a history.
/// </summary>
/// <remarks>
///     Positions are checked when a command is executed, not when it is created. Commands for an item that isn't there
///     fail with an <see cref="InvalidOperationException" />, and for a position that isn't there with an
///     <see cref="ArgumentOutOfRangeException" />.
/// </remarks>
public static class EditCommands
{
    /// <summary>
    ///     Adds a canvas to a manifest, a manifest or collection to a collection, an annotation page to a canvas, or an
    ///     annotation to an annotation page.
    /// </summary>
    /// <param name="parent">The resource to add it to.</param>
    /// <param name="item">What to add.</param>
    /// <param name="index">Its position in <c>Items</c>; by default, the end.</param>
    public static IEditCommand Insert(IBaseItem parent, IBaseItem item, int? index = null)
    {
        if (item is null) throw new ArgumentNullException(nameof(item));

        var items = GetItems(parent);
        var fits = parent switch
        {
            Collection => item is Manifest or Collection,
            Manifest => item is Canvas,
            Canvas => item is AnnotationPage,
            _ => item is Annotation
        };
        if (!fits) throw new ArgumentException($"A {parent.GetType().Name} can't contain a {item.GetType().Name}.", nameof(item));

        return ListEdit<IBaseItem>.Insert(items, item, index);
    }

    /// <summary>
    ///     Removes an item from the resource that contains it. With a canvas, the references to it are removed from the ranges
    ///     of the manifest. Other references, such as <c>Start</c>, stay.
    /// </summary>
    /// <param name="parent">The resource that contains it: a collection, manifest, canvas, or annotation page.</param>
    /// <param name="item">The item, also an annotation page in <see cref="Canvas.Annotations" />.</param>
    public static IEditCommand Remove(IBaseItem parent, IBaseItem item)
    {
        if (item is null) throw new ArgumentNullException(nameof(item));

        var items = GetItems(parent);
        if (parent is Manifest manifest && item is Canvas removed) return new EditGroup(RemoveCanvas(manifest, removed));

        return IsInAnnotations(parent, item, out var canvas, out var page)
            ? ListEdit<AnnotationPage>.Remove(() => canvas.Annotations, page)
            : ListEdit<IBaseItem>.Remove(items, item);
    }

    /// <summary>Moves an item among its siblings.</summary>
    /// <param name="parent">The resource that contains it: a collection, manifest, canvas, or annotation page.</param>
    /// <param name="item">The item, also an annotation page in <see cref="Canvas.Annotations" />.</param>
    /// <param name="index">Its position in the same list after the move.</param>
    public static IEditCommand Move(IBaseItem parent, IBaseItem item, int index)
    {
        if (item is null) throw new ArgumentNullException(nameof(item));

        var items = GetItems(parent);
        return IsInAnnotations(parent, item, out var canvas, out var page)
            ? ListEdit<AnnotationPage>.Move(() => canvas.Annotations, page, index)
            : ListEdit<IBaseItem>.Move(items, item, index);
    }

    /// <summary>
    ///     Adds an annotation, such as an image, to the first annotation page of a canvas, which is created if there is none.
    ///     Like <see cref="Canvas.AddAnnotation" />, it replaces an annotation with the same id.
    /// </summary>
    public static IEditCommand AddAnnotation(Canvas canvas, Annotation annotation)
    {
        if (canvas is null) throw new ArgumentNullException(nameof(canvas));
        if (annotation is null) throw new ArgumentNullException(nameof(annotation));

        return new EditGroup(AddAnnotationSteps(canvas, annotation));
    }

    /// <summary>
    ///     Adds an annotation page to <see cref="Canvas.Annotations" />, which is the place for everything that isn't painted on
    ///     the canvas, such as comments and transcriptions. <see cref="Insert" /> adds it to the painted content.
    /// </summary>
    /// <param name="canvas">The canvas to add it to.</param>
    /// <param name="page">The page, either with its annotations or as a reference to one that has to be downloaded.</param>
    /// <param name="index">Its position in <see cref="Canvas.Annotations" />; by default, the end.</param>
    public static IEditCommand InsertAnnotationPage(Canvas canvas, AnnotationPage page, int? index = null)
    {
        if (canvas is null) throw new ArgumentNullException(nameof(canvas));
        if (page is null) throw new ArgumentNullException(nameof(page));

        return ListEdit<AnnotationPage>.Insert(() => canvas.Annotations, page, index);
    }

    /// <summary>Adds a metadata entry.</summary>
    /// <param name="node">The resource to add it to.</param>
    /// <param name="entry">The entry.</param>
    /// <param name="index">Its position; by default, the end.</param>
    public static IEditCommand InsertMetadata<TNode>(BaseNode<TNode> node, Metadata entry, int? index = null) where TNode : BaseNode<TNode>
    {
        CheckNode(node);
        return ListEdit<Metadata>.Insert(() => node.Metadata, entry ?? throw new ArgumentNullException(nameof(entry)), index);
    }

    /// <summary>Removes a metadata entry.</summary>
    public static IEditCommand RemoveMetadata<TNode>(BaseNode<TNode> node, Metadata entry) where TNode : BaseNode<TNode>
    {
        CheckNode(node);
        return ListEdit<Metadata>.Remove(() => node.Metadata, entry ?? throw new ArgumentNullException(nameof(entry)));
    }

    /// <summary>Moves a metadata entry. <paramref name="index" /> is its position after the move.</summary>
    public static IEditCommand MoveMetadata<TNode>(BaseNode<TNode> node, Metadata entry, int index) where TNode : BaseNode<TNode>
    {
        CheckNode(node);
        return ListEdit<Metadata>.Move(() => node.Metadata, entry ?? throw new ArgumentNullException(nameof(entry)), index);
    }

    /// <summary>
    ///     Puts a new metadata entry in the place of another one, for changing its label or value. Can be coalesced if each
    ///     command replaces the entry of the one before.
    /// </summary>
    public static IEditCommand ReplaceMetadata<TNode>(BaseNode<TNode> node, Metadata entry, Metadata replacement) where TNode : BaseNode<TNode>
    {
        CheckNode(node);
        if (entry is null) throw new ArgumentNullException(nameof(entry));
        if (replacement is null) throw new ArgumentNullException(nameof(replacement));
        if (ReferenceEquals(entry, replacement)) throw new ArgumentException("The replacement has to be a new entry.", nameof(replacement));

        return ListEdit<Metadata>.Replace(() => node.Metadata, entry, replacement);
    }

    /// <summary>Replaces the label, in all its languages.</summary>
    public static IEditCommand SetLabel<TNode>(BaseNode<TNode> node, IReadOnlyCollection<Label> label) where TNode : BaseNode<TNode>
    {
        CheckNode(node);
        if (label is null) throw new ArgumentNullException(nameof(label));

        return new ValueEdit<IReadOnlyCollection<Label>>(node, nameof(node.Label), () => node.Label, x => node.SetLabel(x), label.ToArray(),
            (x, y) => x.Select(l => (l.Value, l.Language)).SequenceEqual(y.Select(l => (l.Value, l.Language))));
    }

    /// <summary>Replaces the summary, in all its languages.</summary>
    public static IEditCommand SetSummary<TNode>(BaseNode<TNode> node, IReadOnlyCollection<Description> summary) where TNode : BaseNode<TNode>
    {
        CheckNode(node);
        if (summary is null) throw new ArgumentNullException(nameof(summary));

        return new ValueEdit<IReadOnlyCollection<Description>>(node, nameof(node.Summary), () => node.Summary, x => node.SetSummary(x), summary.ToArray(),
            (x, y) => x.Select(d => (d.Value, d.Language)).SequenceEqual(y.Select(d => (d.Value, d.Language))));
    }

    /// <summary>Replaces the rights statement, or removes it if <paramref name="rights" /> is null.</summary>
    public static IEditCommand SetRights<TNode>(BaseNode<TNode> node, Rights? rights) where TNode : BaseNode<TNode>
    {
        CheckNode(node);
        return Set(node, nameof(node.Rights), () => node.Rights, x => node.SetRights(x), rights);
    }

    /// <summary>Replaces the required statement, or removes it if <paramref name="requiredStatement" /> is null.</summary>
    public static IEditCommand SetRequiredStatement<TNode>(BaseNode<TNode> node, RequiredStatement? requiredStatement) where TNode : BaseNode<TNode>
    {
        CheckNode(node);
        return Set(node, nameof(node.RequiredStatement), () => node.RequiredStatement, x => node.SetRequiredStatement(x), requiredStatement);
    }

    /// <summary>
    ///     Adds a behavior, unless the resource has it already. A <c>viewingHint</c> that was read from a 2.x document becomes
    ///     a behavior in the same step: it would otherwise still be written to 2.x, but no longer to 3.0.
    /// </summary>
    public static IEditCommand AddBehavior<TNode>(BaseNode<TNode> node, Behavior behavior) where TNode : BaseNode<TNode>
    {
        CheckNode(node);
        if (behavior is null) throw new ArgumentNullException(nameof(behavior));

        return new EditGroup(AddBehaviorSteps(node, behavior));
    }

    /// <summary>
    ///     Removes a behavior, if the resource has it. This includes one that a 2.x document states as its <c>viewingHint</c>.
    /// </summary>
    public static IEditCommand RemoveBehavior<TNode>(BaseNode<TNode> node, Behavior behavior) where TNode : BaseNode<TNode>
    {
        CheckNode(node);
        if (behavior is null) throw new ArgumentNullException(nameof(behavior));

        return new EditGroup(RemoveBehaviorSteps(node, behavior));
    }

    /// <summary>
    ///     Replaces the value of another property whose setter can also restore the old value. Commands with the same target
    ///     and property can be coalesced.
    /// </summary>
    /// <param name="target">The object with the property.</param>
    /// <param name="property">The name of the property.</param>
    /// <param name="get">Returns the value the document stores.</param>
    /// <param name="set">Stores a value. Undoing calls it with what <paramref name="get" /> returned before, which is null if there was no
    ///     value. Setters for numbers and dates, such as <see cref="Canvas.SetDuration" />, can't store that.</param>
    /// <param name="value">The new value.</param>
    public static IEditCommand Set<T>(object target, string property, Func<T> get, Action<T> set, T value)
    {
        if (target is null) throw new ArgumentNullException(nameof(target));
        if (property is null) throw new ArgumentNullException(nameof(property));
        if (get is null) throw new ArgumentNullException(nameof(get));
        if (set is null) throw new ArgumentNullException(nameof(set));

        return new ValueEdit<T>(target, property, get, set, value, EqualityComparer<T>.Default.Equals);
    }

    /// <summary>
    ///     Combines commands into one step. They are executed one after the other. If one fails, those before it are taken back.
    /// </summary>
    public static IEditCommand Group(params IEditCommand[] commands)
    {
        if (commands is null) throw new ArgumentNullException(nameof(commands));
        if (commands.Contains(null!)) throw new ArgumentException("A command is null.", nameof(commands));

        return new EditGroup(commands.ToArray());
    }

    private static Func<IReadOnlyCollection<IBaseItem>> GetItems(IBaseItem parent)
    {
        return parent switch
        {
            null => throw new ArgumentNullException(nameof(parent)),
            Collection x => () => x.Items,
            Manifest x => () => x.Items,
            Canvas x => () => x.Items,
            AnnotationPage x => () => x.Items,
            Structure => throw new ArgumentException("Use a RangeTree to change ranges.", nameof(parent)),
            _ => throw new ArgumentException($"A {parent.GetType().Name} has no items.", nameof(parent))
        };
    }

    private static bool IsInAnnotations(IBaseItem parent, IBaseItem item, out Canvas canvas, out AnnotationPage page)
    {
        canvas = (parent as Canvas)!;
        page = (item as AnnotationPage)!;
        return canvas is not null && page is not null && canvas.Annotations.Contains(page);
    }

    private static IEnumerable<IEditCommand> RemoveCanvas(Manifest manifest, Canvas canvas)
    {
        yield return ListEdit<IBaseItem>.Remove(() => manifest.Items, canvas);

        var scope = new ManifestScope(manifest);
        if (scope.FindCanvas(canvas.Id) is not null) yield break; // another one with the same id

        foreach (var range in scope.Ranges)
            foreach (var reference in range.Items.Where(x => x is CanvasReference or Canvas && CanvasGeometry.SplitFragment(x.Id).Id == canvas.Id).ToList())
                yield return ListEdit<IBaseItem>.Remove(() => range.Items, reference);
    }

    // Not with Canvas.AddAnnotation, which replaces the list of the page. Change tracking couldn't match the two lists after that.
    private static IEnumerable<IEditCommand> AddAnnotationSteps(Canvas canvas, Annotation annotation)
    {
        // An annotation with the same id is replaced on its own page.
        var pages = canvas.Items.OfType<AnnotationPage>().ToList();
        if ((pages.Find(x => x.Items.OfType<Annotation>().Any(y => y.Id == annotation.Id)) ?? pages.FirstOrDefault()) is not { } page)
        {
            yield return ListEdit<IBaseItem>.Insert(() => canvas.Items, new AnnotationPage($"{canvas.Id}/page").AddItem(annotation));
            yield break;
        }

        foreach (var replaced in page.Items.OfType<Annotation>().Where(x => x.Id == annotation.Id).ToList())
            yield return ListEdit<IBaseItem>.Remove(() => page.Items, replaced);

        yield return ListEdit<IBaseItem>.Insert(() => page.Items, annotation);
    }

    private static IEnumerable<IEditCommand> AddBehaviorSteps<TNode>(BaseNode<TNode> node, Behavior behavior) where TNode : BaseNode<TNode>
    {
        if (GetViewingHintBehavior(node) is { } existing)
        {
            if (existing.Value == behavior.Value) yield break;

            yield return ClearViewingHint(node);
            yield return ListEdit<Behavior>.Insert(() => node.Behavior, existing);
        }

        if (node.Behavior.All(x => x.Value != behavior.Value)) yield return ListEdit<Behavior>.Insert(() => node.Behavior, behavior);
    }

    private static IEnumerable<IEditCommand> RemoveBehaviorSteps<TNode>(BaseNode<TNode> node, Behavior behavior) where TNode : BaseNode<TNode>
    {
        if (GetViewingHintBehavior(node)?.Value == behavior.Value) yield return ClearViewingHint(node);

        foreach (var removed in node.Behavior.Where(x => x.Value == behavior.Value).ToList())
            yield return ListEdit<Behavior>.Remove(() => node.Behavior, removed);
    }

#pragma warning disable CS0618 // The only place where the model keeps what a 2.x document said.
    /// <summary>
    ///     Returns the behavior that a 2.x document states as its <c>viewingHint</c>. If there are behaviors too, the hint may
    ///     be computed from them. And <c>top</c>, which marks the topmost range, has never been a behavior.
    /// </summary>
    internal static Behavior? GetViewingHintBehavior<TNode>(BaseNode<TNode> node) where TNode : BaseNode<TNode>
    {
        return node.Behavior.Count == 0 && node.ViewingHint is { } hint && hint.Value != "top" ? new Behavior(hint.Value) : null;
    }

    private static IEditCommand ClearViewingHint<TNode>(BaseNode<TNode> node) where TNode : BaseNode<TNode>
    {
        return Set(node, nameof(node.ViewingHint), () => node.ViewingHint, x => node.SetViewingHint(x), null);
    }
#pragma warning restore CS0618

    private static void CheckNode(object node)
    {
        if (node is null) throw new ArgumentNullException(nameof(node));
    }
}
