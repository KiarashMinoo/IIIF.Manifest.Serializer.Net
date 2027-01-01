using System.ComponentModel;
using System.Windows.Input;

namespace IIIF.Manifests.Serializer.Editor;

/// <summary>
///     The changes made to a document, for undoing and redoing them one by one. It is independent of change tracking:
///     <c>HasChanges</c> and <c>GetChanges()</c> compare the document with its last accepted state, no matter how it got
///     there. Not thread-safe: use it from the UI thread.
/// </summary>
/// <remarks>
///     Make all changes of a document through its history. After others, undoing still works, but may not restore exactly
///     what was there.
/// </remarks>
public sealed class EditHistory : INotifyPropertyChanged
{
    private readonly List<IEditCommand> _undo = [];
    private readonly List<IEditCommand> _redo = [];
    private readonly Command _undoCommand;
    private readonly Command _redoCommand;
    private bool _canMerge;
    private bool _isRunning;
    private bool _couldUndo;
    private bool _couldRedo;

    /// <summary>Creates an empty history.</summary>
    /// <param name="maxDepth">How many steps can be undone. With more, the oldest are forgotten.</param>
    public EditHistory(int maxDepth = 100)
    {
        if (maxDepth < 0) throw new ArgumentOutOfRangeException(nameof(maxDepth));

        MaxDepth = maxDepth;
        _undoCommand = new Command(() => CanUndo, () => Undo());
        _redoCommand = new Command(() => CanRedo, () => Redo());
    }

    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Raised when a step is done, or has failed. Only then is the document in a state that is meant to be seen.</summary>
    internal event EventHandler? Completed;

    /// <summary>Whether a step is being made, which can consist of several changes of the document.</summary>
    internal bool IsRunning => _isRunning;

    /// <summary>How many steps can be undone.</summary>
    public int MaxDepth { get; }

    /// <summary>Whether there is a step to undo.</summary>
    public bool CanUndo => _undo.Count > 0;

    /// <summary>Whether there is a step to redo.</summary>
    public bool CanRedo => _redo.Count > 0;

    /// <summary><see cref="Undo" /> for a button or a keyboard shortcut.</summary>
    public ICommand UndoCommand => _undoCommand;

    /// <summary><see cref="Redo" /> for a button or a keyboard shortcut.</summary>
    public ICommand RedoCommand => _redoCommand;

    /// <summary>Makes a change and remembers it. What was undone before can't be redone afterwards.</summary>
    /// <param name="command">The change. Every command can be executed only once.</param>
    /// <param name="coalesce">
    ///     True for the many small changes of one action, such as dragging a slider or typing. Changes of the same value
    ///     are then undone in one step, until <see cref="EndCoalescing" /> or anything else happens.
    /// </param>
    /// <returns>False if there was nothing to change.</returns>
    /// <exception cref="InvalidOperationException">Another change is being made, and this is called from one of its events.</exception>
    public bool Execute(IEditCommand command, bool coalesce = false)
    {
        if (command is null) throw new ArgumentNullException(nameof(command));
        if (!Run(command.Do))
        {
            Completed?.Invoke(this, EventArgs.Empty);
            return false;
        }

        _redo.Clear();
        if (!coalesce || !_canMerge || _undo.Count == 0 || !_undo[^1].TryMerge(command))
        {
            _undo.Add(command);
            if (_undo.Count > MaxDepth) _undo.RemoveAt(0);
        }

        _canMerge = coalesce;
        Notify();
        Completed?.Invoke(this, EventArgs.Empty);
        return true;
    }

    /// <summary>
    ///     Starts a new step with the next change. Call it when a continuous action ends, e.g. when the pointer is released or
    ///     a field loses the focus, and when the document is saved.
    /// </summary>
    public void EndCoalescing()
    {
        _canMerge = false;
    }

    /// <summary>Takes back the last step.</summary>
    /// <returns>False if there is none.</returns>
    public bool Undo()
    {
        return Step(_undo, _redo, x => x.Undo());
    }

    /// <summary>Repeats the step that was undone last.</summary>
    /// <returns>False if there is none.</returns>
    public bool Redo()
    {
        return Step(_redo, _undo, x => x.Do());
    }

    /// <summary>Forgets all steps, e.g. because another document is opened. The document stays as it is.</summary>
    public void Clear()
    {
        if (_isRunning) throw CreateRunningException();

        _undo.Clear();
        _redo.Clear();
        _canMerge = false;
        Notify();
    }

    private bool Step(List<IEditCommand> from, List<IEditCommand> to, Action<IEditCommand> action)
    {
        if (from.Count == 0) return false;

        var command = from[^1];
        Run(() =>
        {
            action(command);
            return true;
        });

        from.RemoveAt(from.Count - 1);
        to.Add(command);
        _canMerge = false;
        Notify();
        Completed?.Invoke(this, EventArgs.Empty);
        return true;
    }

    // A change made in an event of another one would be remembered in the wrong order.
    private bool Run(Func<bool> action)
    {
        if (_isRunning) throw CreateRunningException();

        _isRunning = true;
        try
        {
            var result = action();
            _isRunning = false;
            return result;
        }
        catch
        {
            _isRunning = false;
            Completed?.Invoke(this, EventArgs.Empty);
            throw;
        }
    }

    private static InvalidOperationException CreateRunningException()
    {
        return new InvalidOperationException("The history can't be used while it is changing the document.");
    }

    private void Notify()
    {
        var undoChanged = _couldUndo != CanUndo;
        var redoChanged = _couldRedo != CanRedo;
        _couldUndo = CanUndo;
        _couldRedo = CanRedo;

        if (undoChanged)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CanUndo)));
            _undoCommand.NotifyChanged();
        }

        if (redoChanged)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CanRedo)));
            _redoCommand.NotifyChanged();
        }
    }

    private sealed class Command(Func<bool> canExecute, Action execute) : ICommand
    {
        public event EventHandler? CanExecuteChanged;

        public bool CanExecute(object? parameter)
        {
            return canExecute();
        }

        public void Execute(object? parameter)
        {
            execute();
        }

        public void NotifyChanged()
        {
            CanExecuteChanged?.Invoke(this, EventArgs.Empty);
        }
    }
}
