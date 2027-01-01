using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;

namespace IIIF.Manifests.Serializer.Editor.Wpf.Tests;

/// <summary>Finds and uses what is in a window.</summary>
internal static class Ui
{
    /// <summary>Returns the visible elements of a type, from top to bottom.</summary>
    public static IEnumerable<T> Find<T>(DependencyObject root) where T : UIElement
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is UIElement { IsVisible: false }) continue;
            if (child is T match) yield return match;
            foreach (var other in Find<T>(child)) yield return other;
        }
    }

    public static void Press(this ButtonBase button)
    {
        button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        if (button.Command?.CanExecute(null) == true) button.Command.Execute(null);
    }

    public static void Click(DependencyObject root, string toolTip, int index = 0)
    {
        Find<Button>(root).Where(x => x.ToolTip as string == toolTip).ElementAt(index).Press();
    }

    /// <summary>Waits until bindings, layout, and everything that was put off are done.</summary>
    public static async Task SettleAsync()
    {
        await Dispatcher.CurrentDispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
    }
}
