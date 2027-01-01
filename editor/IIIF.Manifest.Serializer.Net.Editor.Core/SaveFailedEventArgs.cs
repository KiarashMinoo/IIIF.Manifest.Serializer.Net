namespace IIIF.Manifests.Serializer.Editor;

/// <summary>Tells why <see cref="EditorDocument.SaveCommand" /> couldn't save.</summary>
public sealed class SaveFailedEventArgs(Exception exception) : EventArgs
{
    /// <summary>What the writer, or the serializer, has thrown.</summary>
    public Exception Exception { get; } = exception;
}
