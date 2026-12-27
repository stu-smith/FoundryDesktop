using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace WhiteLightRising.Foundry;

/// <summary>
/// Paints a window's title bar and border to match the theme. WPF leaves the non-client area
/// to Windows, so this goes through DWM: light or dark mode for the caption buttons, then
/// explicit caption, border and title colours taken from the theme resources. FoundryTheme calls
/// it again for every open window when the theme changes.
/// </summary>
/// <remarks>
/// The colour attributes need Windows 11; on Windows 10 DWM ignores them and the window still
/// gets the stock light or dark frame. Every call's result is ignored — a frame that stays light is
/// cosmetic, never worth an exception.
/// </remarks>
public static class WindowFrame
{
    private const int DwmwaUseImmersiveDarkModeBefore20H1 = 19;
    private const int DwmwaUseImmersiveDarkMode = 20;
    private const int DwmwaBorderColor = 34;
    private const int DwmwaCaptionColor = 35;
    private const int DwmwaTextColor = 36;
    private const int GwlStyle = -16;
    private const int WsMinimizeBox = 0x20000;

    /// <summary>Themes the window's frame, now if it already has a handle or else as soon as it gets one.</summary>
    public static void Apply(Window window)
    {
        if (new WindowInteropHelper(window).Handle != IntPtr.Zero)
            Paint(window);
        else
            window.SourceInitialized += (_, _) => Paint(window);
    }

    /// <summary>
    /// Takes the minimize button off a resizable window, which WPF's ResizeMode cannot do on its own
    /// (an owned window minimized away from its owner is just lost).
    /// </summary>
    public static void HideMinimizeButton(Window window)
    {
        window.SourceInitialized += (_, _) =>
        {
            IntPtr hwnd = new WindowInteropHelper(window).Handle;
            if (hwnd == IntPtr.Zero) return;
            int style = GetWindowLong(hwnd, GwlStyle);
            SetWindowLong(hwnd, GwlStyle, style & ~WsMinimizeBox);
        };
    }

    private static void Paint(Window window)
    {
        IntPtr hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero) return;

        try
        {
            int dark = FoundryTheme.IsDark ? 1 : 0;
            if (DwmSetWindowAttribute(hwnd, DwmwaUseImmersiveDarkMode, ref dark, sizeof(int)) != 0)
                DwmSetWindowAttribute(hwnd, DwmwaUseImmersiveDarkModeBefore20H1, ref dark, sizeof(int));

            // The caption matches the menu bar beneath it, so the two read as one strip.
            SetColour(hwnd, DwmwaCaptionColor, "PanelColor");
            SetColour(hwnd, DwmwaBorderColor, "BorderColor");
            SetColour(hwnd, DwmwaTextColor, "TextColor");
        }
        catch (DllNotFoundException)
        {
        }
        catch (EntryPointNotFoundException)
        {
        }
    }

    private static void SetColour(IntPtr hwnd, int attribute, string resourceKey)
    {
        if (Application.Current?.TryFindResource(resourceKey) is not Color colour) return;

        // COLORREF is 0x00BBGGRR.
        int colorRef = colour.R | (colour.G << 8) | (colour.B << 16);
        DwmSetWindowAttribute(hwnd, attribute, ref colorRef, sizeof(int));
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    [DllImport("user32.dll")]
    private static extern int GetWindowLong(IntPtr hwnd, int index);

    [DllImport("user32.dll")]
    private static extern int SetWindowLong(IntPtr hwnd, int index, int value);
}
