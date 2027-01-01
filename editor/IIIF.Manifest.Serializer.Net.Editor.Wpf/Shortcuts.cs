using System.Windows;
using System.Windows.Input;

namespace IIIF.Manifests.Serializer.Editor.Wpf;

/// <summary>Runs the commands of a document for those of WPF, and with them for their keyboard shortcuts.</summary>
internal static class Shortcuts
{
    /// <summary>
    ///     Handles a command before the controls inside an element see it. A text box would otherwise undo its own changes,
    ///     past the history of the document.
    /// </summary>
    /// <param name="element">Where the command applies.</param>
    /// <param name="command">The command of WPF.</param>
    /// <param name="getTarget">Returns the command to run instead. Without one, this isn't the place to handle it.</param>
    public static void Add(UIElement element, RoutedUICommand command, Func<ICommand?> getTarget)
    {
        // Makes the shortcut work wherever the focus is. The handlers of a binding wouldn't do: it lets the command pass when it can't be executed.
        element.CommandBindings.Add(new CommandBinding(command));
        CommandManager.AddPreviewCanExecuteHandler(element, (_, e) =>
        {
            if (e.Command != command || getTarget() is not { } target) return;

            e.CanExecute = target.CanExecute(null);
            e.Handled = true;
        });
        CommandManager.AddPreviewExecutedHandler(element, (_, e) =>
        {
            if (e.Command != command || getTarget() is not { } target) return;

            if (target.CanExecute(null)) target.Execute(null);
            e.Handled = true;
        });
    }
}
