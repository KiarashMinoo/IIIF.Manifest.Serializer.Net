using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Maui.Dispatching;
using Xunit;

// All tests share one UI thread.
[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace IIIF.Manifests.Serializer.Viewer.Maui.Tests;

/// <summary>
///     A UI thread without a user interface. MAUI has none outside of the platforms.
/// </summary>
internal sealed class UiThread : SynchronizationContext, IDispatcher, IDispatcherProvider
{
    private static readonly Lazy<UiThread> Instance = new(() => new UiThread());

    private readonly BlockingCollection<Action> _queue = [];
    private readonly Thread _thread;

    private UiThread()
    {
        DispatcherProvider.SetCurrent(this);
        _thread = new Thread(() =>
        {
            SetSynchronizationContext(this);
            foreach (var action in _queue.GetConsumingEnumerable()) action();
        }) { IsBackground = true };
        _thread.Start();
    }

    public bool IsDispatchRequired => Thread.CurrentThread != _thread;

    public static async Task RunAsync(Func<Task> test)
    {
        await Instance.Value.DispatchAsync(test).WaitAsync(TimeSpan.FromSeconds(30));
    }

    /// <summary>Lets the UI thread work until a condition is met.</summary>
    public static async Task WaitUntilAsync(Func<bool> condition, string because)
    {
        for (var end = DateTime.UtcNow.AddSeconds(10); !condition(); await Task.Delay(5))
            if (DateTime.UtcNow > end)
                throw new TimeoutException($"Waited in vain until {because}.");
    }

    public IDispatcher? GetForCurrentThread()
    {
        return IsDispatchRequired ? null : this;
    }

    public bool Dispatch(Action action)
    {
        _queue.Add(action);
        return true;
    }

    public bool DispatchDelayed(TimeSpan delay, Action action)
    {
        _ = Task.Delay(delay).ContinueWith(_ => Dispatch(action), TaskScheduler.Default);
        return true;
    }

    public IDispatcherTimer CreateTimer()
    {
        return new DispatcherTimer(this);
    }

    public override void Post(SendOrPostCallback d, object? state)
    {
        Dispatch(() => d(state));
    }

    private sealed class DispatcherTimer(UiThread thread) : IDispatcherTimer
    {
        public event EventHandler? Tick;

        public TimeSpan Interval { get; set; }

        public bool IsRepeating { get; set; } = true;

        public bool IsRunning { get; private set; }

        public void Start()
        {
            if (IsRunning) return;

            IsRunning = true;
            thread.DispatchDelayed(Interval, OnTick);
        }

        public void Stop()
        {
            IsRunning = false;
        }

        private void OnTick()
        {
            if (!IsRunning) return;

            IsRunning = false;
            if (IsRepeating) Start();
            Tick?.Invoke(this, EventArgs.Empty);
        }
    }
}
