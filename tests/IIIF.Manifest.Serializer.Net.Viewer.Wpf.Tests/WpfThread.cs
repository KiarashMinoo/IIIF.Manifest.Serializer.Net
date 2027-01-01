using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using Xunit;

// All tests share one UI thread, and some of them the browser's data folder.
[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace IIIF.Manifests.Serializer.Viewer.Wpf.Tests;

/// <summary>
///     The UI thread for the tests. Xunit.StaFact would do the same, but its license isn't one this repository accepts.
/// </summary>
internal static class WpfThread
{
    private static readonly Lazy<Dispatcher> LazyDispatcher = new(Start);

    public static async Task RunAsync(Func<Task> test)
    {
        await (await LazyDispatcher.Value.InvokeAsync(test).Task).WaitAsync(TimeSpan.FromSeconds(60));
    }

    /// <summary>Lets the UI thread work until a condition is met.</summary>
    public static async Task WaitUntilAsync(Func<bool> condition, string because)
    {
        for (var end = DateTime.UtcNow.AddSeconds(15); !condition(); await Task.Delay(15))
            if (DateTime.UtcNow > end)
                throw new TimeoutException($"Waited in vain until {because}.");
    }

    private static Dispatcher Start()
    {
        var started = new TaskCompletionSource<Dispatcher>();
        var thread = new Thread(() =>
        {
            started.SetResult(Dispatcher.CurrentDispatcher);
            Dispatcher.Run();
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return started.Task.Result;
    }
}
