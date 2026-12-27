using System.Windows.Threading;

namespace WhiteLightRising.Foundry;

/// <summary>One thing an app loads at startup, as the splash screen describes it.</summary>
/// <param name="Status">Shown while it runs, such as "Loading instruments…".</param>
/// <param name="Run">
/// Runs on the calling (UI) thread; use <c>Task.Run</c> inside for work that can leave it. Report 0 to
/// 1 for a step long enough to have progress of its own.
/// </param>
/// <param name="Weight">Its share of the bar, relative to the other steps: roughly how long it takes.</param>
public sealed record StartupStep(string Status, Func<IProgress<double>, Task> Run, double Weight = 1)
{
    public StartupStep(string status, Action run, double weight = 1)
        : this(status, _ => { run(); return Task.CompletedTask; }, weight)
    {
    }
}

public static class FoundryStartup
{
    /// <summary>
    /// Shows the splash screen, runs the steps in order, and returns once the splash screen has gone.
    /// If a step throws, the splash screen is taken down first and the exception carries on to the
    /// caller, which should say what went wrong and shut the app down.
    /// </summary>
    public static async Task RunAsync(FoundryApp app, string version, IReadOnlyList<StartupStep> steps, TimeSpan? minimum = null)
    {
        FoundrySplash splash = FoundrySplash.Show(app, version, minimum);
        try
        {
            double total = steps.Sum(step => step.Weight);
            double done = 0;
            foreach (StartupStep step in steps)
            {
                double before = done;
                splash.Report(step.Status, before / total);
                await step.Run(new Reporter(part => splash.Report(step.Status, (before + step.Weight * Math.Clamp(part, 0, 1)) / total)));
                done += step.Weight;

                // Lets the UI thread catch up between steps that never leave it.
                await Dispatcher.Yield(DispatcherPriority.Background);
            }
        }
        catch
        {
            splash.Dismiss();
            throw;
        }

        await splash.FinishAsync();
    }

    /// <summary>Unlike <see cref="Progress{T}"/>, reports straight away, so a report cannot arrive after its step has ended.</summary>
    private sealed class Reporter(Action<double> report) : IProgress<double>
    {
        public void Report(double value) => report(value);
    }
}
