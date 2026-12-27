using System.Windows;

namespace WhiteLightRising.Foundry;

/// <summary>Where a window was, for an app's settings file. The position and size are those it has when not maximized.</summary>
public sealed record WindowPlacement(double Left, double Top, double Width, double Height, bool IsMaximized)
{
    /// <summary>How much of the title bar must be on a screen for the window to be found and dragged.</summary>
    private const double Grip = 100;

    public static WindowPlacement? Of(Window window)
    {
        Rect bounds = window.WindowState == WindowState.Normal ? new(window.Left, window.Top, window.ActualWidth, window.ActualHeight) : window.RestoreBounds;
        bool known = !bounds.IsEmpty && double.IsFinite(bounds.X + bounds.Y) && bounds is { Width: > 0, Height: > 0 };
        return known ? new(bounds.X, bounds.Y, bounds.Width, bounds.Height, window.WindowState == WindowState.Maximized) : null;
    }

    /// <summary>
    /// Call before the window is shown. The size is always used; the position only if it is still on a
    /// screen, since the monitor it was on may have gone. Otherwise the window keeps its own start-up place.
    /// </summary>
    public void ApplyTo(Window window)
    {
        if (Width > 0 && Height > 0 && double.IsFinite(Width + Height))
        {
            window.Width = Math.Max(window.MinWidth, Width);
            window.Height = Math.Max(window.MinHeight, Height);
        }

        Rect screens = new(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop,
            SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
        if (IsReachable(screens))
        {
            window.WindowStartupLocation = WindowStartupLocation.Manual;
            window.Left = Left;
            window.Top = Top;
        }

        if (IsMaximized) window.WindowState = WindowState.Maximized;
    }

    /// <param name="screens">The rectangle round every monitor.</param>
    public bool IsReachable(Rect screens) =>
        Left + Width >= screens.Left + Grip && Left <= screens.Right - Grip && Top >= screens.Top - 10 && Top <= screens.Bottom - Grip;
}
