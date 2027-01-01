namespace IIIF.Manifests.Serializer.Editor;

/// <summary>
///     Several changes as one step. The commands are enumerated while they are executed, so each can be created from what
///     the ones before it left. If one fails, those before it are taken back.
/// </summary>
internal sealed class EditGroup(IEnumerable<IEditCommand> commands) : IEditCommand
{
    private List<IEditCommand>? _done;

    public bool Do()
    {
        if (_done is not null)
        {
            foreach (var command in _done) command.Do();
            return true;
        }

        var done = new List<IEditCommand>();
        try
        {
            foreach (var command in commands)
                if (command.Do()) done.Add(command);
        }
        catch
        {
            UndoAll(done);
            throw;
        }

        _done = done;
        return done.Count > 0;
    }

    public void Undo()
    {
        UndoAll(_done!);
    }

    private static void UndoAll(List<IEditCommand> commands)
    {
        for (var i = commands.Count - 1; i >= 0; i--) commands[i].Undo();
    }
}
