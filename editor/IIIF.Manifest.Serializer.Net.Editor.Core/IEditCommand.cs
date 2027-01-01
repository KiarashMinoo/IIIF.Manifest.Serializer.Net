namespace IIIF.Manifests.Serializer.Editor;

/// <summary>
///     A change of a document that can be taken back. <see cref="EditCommands" /> has the common ones. Run it with
///     <see cref="EditHistory.Execute" />.
/// </summary>
public interface IEditCommand
{
    /// <summary>
    ///     Makes the change, also when it is repeated after <see cref="Undo" />. It then has to use the same objects as the
    ///     first time, because later commands may refer to them.
    /// </summary>
    /// <returns>False if there was nothing to change. The command isn't remembered then.</returns>
    bool Do();

    /// <summary>Takes the change back.</summary>
    void Undo();

    /// <summary>
    ///     Takes over the change of the next command, which has just been made, so that both are undone in one step. Only
    ///     called for commands that are executed with <c>coalesce</c>.
    /// </summary>
    /// <returns>False if the commands don't belong together. Both are remembered then.</returns>
    bool TryMerge(IEditCommand next)
    {
        return false;
    }
}
