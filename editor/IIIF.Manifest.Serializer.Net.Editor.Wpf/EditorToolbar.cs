using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;

namespace IIIF.Manifests.Serializer.Editor.Wpf;

/// <summary>
///     Shows the commands of an editor in a bar above its content, e.g. a <see cref="ManifestEditor" />, and runs them for the
///     usual keyboard shortcuts.
/// </summary>
/// <remarks>Buttons whose command isn't set are hidden, and those whose command can't be executed are disabled.</remarks>
public class EditorToolbar : ContentControl
{
    /// <summary>Identifies <see cref="UndoCommand" />.</summary>
    public static readonly DependencyProperty UndoCommandProperty = DependencyProperty.Register(nameof(UndoCommand), typeof(ICommand), typeof(EditorToolbar));

    /// <summary>Identifies <see cref="RedoCommand" />.</summary>
    public static readonly DependencyProperty RedoCommandProperty = DependencyProperty.Register(nameof(RedoCommand), typeof(ICommand), typeof(EditorToolbar));

    /// <summary>Identifies <see cref="AddImageCommand" />.</summary>
    public static readonly DependencyProperty AddImageCommandProperty = DependencyProperty.Register(nameof(AddImageCommand), typeof(ICommand), typeof(EditorToolbar));

    /// <summary>Identifies <see cref="ValidateCommand" />.</summary>
    public static readonly DependencyProperty ValidateCommandProperty = DependencyProperty.Register(nameof(ValidateCommand), typeof(ICommand), typeof(EditorToolbar));

    /// <summary>Identifies <see cref="ExportCommand" />.</summary>
    public static readonly DependencyProperty ExportCommandProperty = DependencyProperty.Register(nameof(ExportCommand), typeof(ICommand), typeof(EditorToolbar));

    /// <summary>Identifies <see cref="SaveCommand" />.</summary>
    public static readonly DependencyProperty SaveCommandProperty = DependencyProperty.Register(nameof(SaveCommand), typeof(ICommand), typeof(EditorToolbar));

    /// <summary>Identifies <see cref="AccentBrush" />.</summary>
    public static readonly DependencyProperty AccentBrushProperty = DependencyProperty.Register(nameof(AccentBrush), typeof(Brush), typeof(EditorToolbar));

    /// <summary>Identifies <see cref="AccentForeground" />.</summary>
    public static readonly DependencyProperty AccentForegroundProperty = DependencyProperty.Register(nameof(AccentForeground), typeof(Brush), typeof(EditorToolbar));

    /// <summary>Identifies <see cref="Texts" />.</summary>
    public static readonly DependencyProperty TextsProperty = DependencyProperty.Register(
        nameof(Texts), typeof(EditorToolbarTexts), typeof(EditorToolbar), new PropertyMetadata(new EditorToolbarTexts()), x => x is not null);

    static EditorToolbar()
    {
        DefaultStyleKeyProperty.OverrideMetadata(typeof(EditorToolbar), new FrameworkPropertyMetadata(typeof(EditorToolbar)));
    }

    /// <summary>Creates a bar without buttons.</summary>
    public EditorToolbar()
    {
        Shortcuts.Add(this, ApplicationCommands.Undo, () => UndoCommand);
        Shortcuts.Add(this, ApplicationCommands.Redo, () => RedoCommand);
        Shortcuts.Add(this, ApplicationCommands.Save, () => SaveCommand);
    }

    /// <summary>Takes back the last change. Also runs for Ctrl+Z.</summary>
    public ICommand? UndoCommand
    {
        get => (ICommand?)GetValue(UndoCommandProperty);
        set => SetValue(UndoCommandProperty, value);
    }

    /// <summary>Repeats what was taken back. Also runs for Ctrl+Y.</summary>
    public ICommand? RedoCommand
    {
        get => (ICommand?)GetValue(RedoCommandProperty);
        set => SetValue(RedoCommandProperty, value);
    }

    /// <summary>Adds an image.</summary>
    public ICommand? AddImageCommand
    {
        get => (ICommand?)GetValue(AddImageCommandProperty);
        set => SetValue(AddImageCommandProperty, value);
    }

    /// <summary>Checks the document.</summary>
    public ICommand? ValidateCommand
    {
        get => (ICommand?)GetValue(ValidateCommandProperty);
        set => SetValue(ValidateCommandProperty, value);
    }

    /// <summary>Exports the document.</summary>
    public ICommand? ExportCommand
    {
        get => (ICommand?)GetValue(ExportCommandProperty);
        set => SetValue(ExportCommandProperty, value);
    }

    /// <summary>Saves the document. Also runs for Ctrl+S.</summary>
    public ICommand? SaveCommand
    {
        get => (ICommand?)GetValue(SaveCommandProperty);
        set => SetValue(SaveCommandProperty, value);
    }

    /// <inheritdoc />
    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        if (GetTemplateChild("Bar") is not ToolBar bar) return;

        // The bar always shows the button of its overflow menu, also when the menu is empty.
        bar.ApplyTemplate();
        if (bar.Template?.FindName("OverflowGrid", bar) is FrameworkElement menu)
            menu.SetBinding(VisibilityProperty, new Binding(nameof(ToolBar.HasOverflowItems)) { Source = bar, Converter = new BooleanToVisibilityConverter() });
    }

    /// <summary>The color of the save button; by default, that of selected items in Windows.</summary>
    public Brush? AccentBrush
    {
        get => (Brush?)GetValue(AccentBrushProperty);
        set => SetValue(AccentBrushProperty, value);
    }

    /// <summary>The color of the text on <see cref="AccentBrush" />.</summary>
    public Brush? AccentForeground
    {
        get => (Brush?)GetValue(AccentForegroundProperty);
        set => SetValue(AccentForegroundProperty, value);
    }

    /// <summary>The texts, for translating them.</summary>
    public EditorToolbarTexts Texts
    {
        get => (EditorToolbarTexts)GetValue(TextsProperty);
        set => SetValue(TextsProperty, value);
    }
}
