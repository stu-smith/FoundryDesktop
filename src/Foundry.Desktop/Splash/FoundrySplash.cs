using System.Windows.Threading;

namespace WhiteLightRising.Foundry;

/// <summary>
/// The splash screen all four apps open with. It has a thread of its own, because loading an app is
/// mostly building its main window, which keeps the UI thread busy and would freeze the bar.
/// <see cref="FoundryStartup"/> is the usual way to use it.
/// </summary>
public sealed class FoundrySplash
{
    private readonly TaskCompletionSource<SplashWindow?> _window = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _closed = new(TaskCreationOptions.RunContinuationsAsynchronously);

    private FoundrySplash()
    {
    }

    /// <summary>Puts the splash screen up and returns at once.</summary>
    /// <param name="minimum">The least time it is visible for; five seconds if not given.</param>
    public static FoundrySplash Show(FoundryApp app, string version, TimeSpan? minimum = null)
    {
        FoundrySplash splash = new();
        Thread thread = new(() => splash.Run(app, version, minimum ?? SplashProgress.DefaultMinimum))
        {
            Name = "Splash screen",
            IsBackground = true, // Never keeps the process alive.
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return splash;
    }

    /// <summary>Says what is being loaded, and how much of the whole is done (0 to 1). Any thread.</summary>
    public void Report(string status, double loaded) => Post(window => window.Report(status, loaded));

    /// <summary>
    /// Call when loading has finished: completes when the splash screen has been up for its minimum
    /// time and has gone.
    /// </summary>
    public Task FinishAsync()
    {
        Post(window => window.Finish());
        return _closed.Task;
    }

    /// <summary>Takes the splash screen down now, for when loading has failed and there is an error to show.</summary>
    public void Dismiss() => Post(window => window.Close());

    private void Post(Action<SplashWindow> action) => _window.Task.ContinueWith(
        task =>
        {
            if (task.Result is { } window && !window.Dispatcher.HasShutdownStarted) window.Dispatcher.BeginInvoke(() => action(window));
        },
        CancellationToken.None,
        TaskContinuationOptions.ExecuteSynchronously,
        TaskScheduler.Default);

    private void Run(FoundryApp app, string version, TimeSpan minimum)
    {
        try
        {
            SplashWindow window = new(app, version, minimum);
            window.Closed += (_, _) => Dispatcher.CurrentDispatcher.BeginInvokeShutdown(DispatcherPriority.Background);
            window.Show();
            _window.SetResult(window);
            Dispatcher.Run();
        }
        catch (Exception exception)
        {
            // A splash screen that cannot be shown must not stop the app from opening.
            System.Diagnostics.Trace.TraceError($"The splash screen failed: {exception}");
            _window.TrySetResult(null);
        }
        finally
        {
            _closed.TrySetResult();
        }
    }
}
