using IIIF.Manifests.Serializer.Nodes;
using IIIF.Manifests.Serializer.Properties;
using IIIF.Manifests.Serializer.Properties.MetadataProperty;
using IIIF.Manifests.Serializer.Shared;

namespace IIIF.Manifests.Serializer.Editor;

/// <summary>
///     What an inspector needs of a resource, independent of its type: <see cref="BaseNode{TBaseNode}" /> has no common base.
/// </summary>
internal abstract class InspectedNode
{
    public abstract IReadOnlyCollection<Label> Label { get; }
    public abstract IReadOnlyCollection<Description> Summary { get; }
    public abstract IReadOnlyCollection<Metadata> Metadata { get; }
    public abstract Rights? Rights { get; }
    public abstract RequiredStatement? RequiredStatement { get; }
    public abstract IReadOnlyCollection<Behavior> Behavior { get; }

    /// <summary>Returns null for resources whose properties can't be edited.</summary>
    public static InspectedNode? Create(IBaseItem? resource)
    {
        return resource switch
        {
            Manifest x => new Node<Manifest>(x),
            Collection x => new Node<Collection>(x),
            Canvas x => new Node<Canvas>(x),
            Structure x => new Node<Structure>(x),
            _ => null
        };
    }

    public abstract IEditCommand SetLabel(IReadOnlyCollection<Label> label);
    public abstract IEditCommand SetSummary(IReadOnlyCollection<Description> summary);
    public abstract IEditCommand SetRights(Rights? rights);
    public abstract IEditCommand SetRequiredStatement(RequiredStatement? statement);
    public abstract IEditCommand InsertMetadata(Metadata entry, int index);
    public abstract IEditCommand RemoveMetadata(Metadata entry);
    public abstract IEditCommand MoveMetadata(Metadata entry, int index);
    public abstract IEditCommand ReplaceMetadata(Metadata entry, Metadata replacement);
    public abstract IEditCommand AddBehavior(Behavior behavior);
    public abstract IEditCommand RemoveBehavior(Behavior behavior);

    private sealed class Node<TNode>(BaseNode<TNode> node) : InspectedNode where TNode : BaseNode<TNode>
    {
        public override IReadOnlyCollection<Label> Label => node.Label;
        public override IReadOnlyCollection<Description> Summary => node.Summary;
        public override IReadOnlyCollection<Metadata> Metadata => node.Metadata;
        public override Rights? Rights => node.Rights;
        public override RequiredStatement? RequiredStatement => node.RequiredStatement;
        public override IReadOnlyCollection<Behavior> Behavior => EditCommands.GetViewingHintBehavior(node) is { } behavior ? [behavior] : node.Behavior;

        public override IEditCommand SetLabel(IReadOnlyCollection<Label> label) => EditCommands.SetLabel(node, label);
        public override IEditCommand SetSummary(IReadOnlyCollection<Description> summary) => EditCommands.SetSummary(node, summary);
        public override IEditCommand SetRights(Rights? rights) => EditCommands.SetRights(node, rights);
        public override IEditCommand SetRequiredStatement(RequiredStatement? statement) => EditCommands.SetRequiredStatement(node, statement);
        public override IEditCommand InsertMetadata(Metadata entry, int index) => EditCommands.InsertMetadata(node, entry, index);
        public override IEditCommand RemoveMetadata(Metadata entry) => EditCommands.RemoveMetadata(node, entry);
        public override IEditCommand MoveMetadata(Metadata entry, int index) => EditCommands.MoveMetadata(node, entry, index);
        public override IEditCommand ReplaceMetadata(Metadata entry, Metadata replacement) => EditCommands.ReplaceMetadata(node, entry, replacement);
        public override IEditCommand AddBehavior(Behavior behavior) => EditCommands.AddBehavior(node, behavior);
        public override IEditCommand RemoveBehavior(Behavior behavior) => EditCommands.RemoveBehavior(node, behavior);
    }
}
