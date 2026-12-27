namespace WhiteLightRising.Foundry;

/// <summary>
/// How full the splash screen's bar is drawn. It is held back to the pace of the minimum time, so an
/// app that loads at once shows a bar that fills smoothly rather than one that sits full and waits;
/// loading that takes longer is shown as it is.
/// </summary>
public static class SplashProgress
{
    /// <summary>The sunrise takes about three seconds; the rest is to enjoy it.</summary>
    public static readonly TimeSpan DefaultMinimum = TimeSpan.FromSeconds(5);

    /// <param name="loaded">How much of the loading is done, 0 to 1.</param>
    /// <param name="elapsed">How long the splash screen has been visible.</param>
    public static double Shown(double loaded, TimeSpan elapsed, TimeSpan minimum)
    {
        double pace = minimum <= TimeSpan.Zero ? 1 : elapsed / minimum;
        return Math.Clamp(Math.Min(loaded, pace), 0, 1);
    }

    public static bool MayClose(bool finished, TimeSpan elapsed, TimeSpan minimum) => finished && elapsed >= minimum;
}
