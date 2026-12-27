using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace WhiteLightRising.Foundry;

/// <summary>
/// The splash screen itself: the app's name over the website's sunrise, and the four apps
/// of the suite with this one lit. It is always dark, whatever the theme, and it runs on its own
/// thread, so it styles everything locally and never touches the application's resources.
/// </summary>
internal sealed class SplashWindow : Window
{
    private const int DwmwaWindowCornerPreference = 33;
    private const int DwmwcpRound = 2;
    private const double BarWidth = 800;
    private const double WindowHeight = 440;

    private static readonly FontFamily _display = new("Segoe UI Variable Display, Segoe UI");
    private static readonly FontFamily _text = new("Segoe UI Variable Text, Segoe UI");

    private readonly TimeSpan _minimum;
    private readonly Stopwatch _visible = new();
    private readonly DispatcherTimer _tick;
    private readonly SunriseView _sunrise;
    private readonly TextBlock _status;
    private readonly Border _bar;
    private double _loaded;
    private bool _finished;
    private bool _leaving;

    public SplashWindow(FoundryApp app, string version, TimeSpan minimum)
    {
        _minimum = minimum;

        Title = app.Name;
        Icon = FoundryResources.Image(app.IconUri);
        Width = BarWidth;
        Height = WindowHeight;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = Solid(0xFF, 0x05060F);
        FontFamily = _text;
        UseLayoutRounding = true;
        AutomationProperties.SetName(this, $"{app.Name} is starting");

        // Implicit styles in Application.Resources would reach these controls from another thread.
        Resources[typeof(TextBlock)] = new Style(typeof(TextBlock));

        Grid root = new();
        _sunrise = new SunriseView(BarWidth, WindowHeight, _visible);
        root.Children.Add(_sunrise);

        // Shade behind the words: the sky at the upper left, and the sea at the foot.
        root.Children.Add(new Border
        {
            Background = new RadialGradientBrush([new(Argb(0x90, 0x05060F), 0), new(Argb(0x5C, 0x05060F), 0.5), new(Argb(0x00, 0x05060F), 1)])
            {
                Center = new Point(0.14, 0.16), GradientOrigin = new Point(0.14, 0.16), RadiusX = 0.55, RadiusY = 0.5,
            },
        });
        root.Children.Add(new Border
        {
            Background = new LinearGradientBrush(
                [new(Argb(0x00, 0x05060F), 0.64), new(Argb(0x40, 0x05060F), 0.78), new(Argb(0xD8, 0x05060F), 0.96)], 90),
        });

        // ---- The app ----
        StackPanel name = new() { Margin = new Thickness(40, 34, 40, 0), VerticalAlignment = VerticalAlignment.Top };
        name.Children.Add(Text("WHITE LIGHT RISING", 11, 0xFF, 0x9EC5FF, FontWeights.SemiBold));
        TextBlock title = Text(app.Name, 44, 0xFF, 0xFFFFFF, FontWeights.Light);
        title.FontFamily = _display;
        title.Margin = new Thickness(-2, 14, 0, 0);
        name.Children.Add(title);
        TextBlock tagline = Text(app.Tagline, 15, 0xFF, 0xC3CEE6);
        tagline.Margin = new Thickness(0, 2, 0, 0);
        name.Children.Add(tagline);
        root.Children.Add(name);

        // ---- The suite ----
        DockPanel foot = new() { Margin = new Thickness(40, 0, 40, 18), VerticalAlignment = VerticalAlignment.Bottom };

        DockPanel statusRow = new() { Margin = new Thickness(0, 20, 0, 0) };
        DockPanel.SetDock(statusRow, Dock.Bottom);
        TextBlock versionText = Text($"Version {version}", 12, 0xFF, 0x8D9BBC);
        DockPanel.SetDock(versionText, Dock.Right);
        statusRow.Children.Add(versionText);
        _status = Text("Starting…", 12, 0xFF, 0xC3CEE6);
        _status.TextTrimming = TextTrimming.CharacterEllipsis;
        statusRow.Children.Add(_status);
        foot.Children.Add(statusRow);

        TextBlock suite = Text($"One of the four apps in the {FoundryApp.SuiteName}", 12, 0xFF, 0xC3CEE6);
        DockPanel.SetDock(suite, Dock.Top);
        foot.Children.Add(suite);

        System.Windows.Controls.Primitives.UniformGrid apps = new() { Rows = 1, Margin = new Thickness(-5, 10, -5, 0) };
        foreach (FoundryApp each in FoundryApp.All) apps.Children.Add(Tile(each, each == app));
        foot.Children.Add(apps);
        root.Children.Add(foot);

        // ---- Progress, along the bottom edge ----
        root.Children.Add(new Border { Height = 3, VerticalAlignment = VerticalAlignment.Bottom, Background = Solid(0x26, 0xFFFFFF) });
        _bar = new Border
        {
            Height = 3,
            Width = 0,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Bottom,
            Background = new SolidColorBrush(app.Accent),
        };
        root.Children.Add(_bar);
        Content = root;

        _tick = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(16) };
        _tick.Tick += (_, _) => Step();
        SourceInitialized += (_, _) =>
        {
            RoundCorners();
            _sunrise.Start();
        };

        // The minimum counts from when it can be seen, not from when it was asked for.
        ContentRendered += (_, _) =>
        {
            _visible.Start();
            _tick.Start();
        };
        Closed += (_, _) =>
        {
            _tick.Stop();
            _sunrise.Stop();
        };
    }

    public void Report(string status, double loaded)
    {
        _status.Text = status;
        _loaded = Math.Max(_loaded, loaded); // Never goes backwards.
    }

    public void Finish()
    {
        _finished = true;
        _loaded = 1;
    }

    private void Step()
    {
        _bar.Width = BarWidth * SplashProgress.Shown(_loaded, _visible.Elapsed, _minimum);
        if (_leaving || !SplashProgress.MayClose(_finished, _visible.Elapsed, _minimum)) return;

        _leaving = true;
        Close();
    }

    private static Border Tile(FoundryApp app, bool current)
    {
        DockPanel content = new();
        Image icon = new() { Source = FoundryResources.Image(app.IconUri), Width = 32, Height = 32, Margin = new Thickness(0, 0, 10, 0) };
        RenderOptions.SetBitmapScalingMode(icon, BitmapScalingMode.HighQuality);
        content.Children.Add(icon);

        TextBlock label = Text(app.Name, 12.5, 0xFF, 0xFFFFFF, current ? FontWeights.SemiBold : FontWeights.Normal);
        label.VerticalAlignment = VerticalAlignment.Center;
        content.Children.Add(label);
        if (!current) content.Opacity = 0.7;

        return new Border
        {
            Child = content,
            Margin = new Thickness(5, 0, 5, 0),
            Padding = new Thickness(10, 9, 8, 9),
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            BorderBrush = current ? new SolidColorBrush(app.Accent) : Solid(0x1F, 0xFFFFFF),
            Background = current
                ? new SolidColorBrush(Color.FromArgb(0xD0, Dim(app.Accent.R), Dim(app.Accent.G), Dim(app.Accent.B)))
                : Solid(0xB4, 0x0A0D18),
        };

        static byte Dim(byte part) => (byte)(part * 0.3);
    }

    private static TextBlock Text(string text, double size, byte alpha, int rgb, FontWeight? weight = null) => new()
    {
        Text = text,
        FontSize = size,
        FontWeight = weight ?? FontWeights.Normal,
        Foreground = Solid(alpha, rgb),
    };

    private static SolidColorBrush Solid(byte alpha, int rgb) => new(Argb(alpha, rgb));

    private static Color Argb(byte alpha, int rgb) => Color.FromArgb(alpha, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);

    /// <summary>Windows 11 rounds and shadows a borderless window when asked; earlier versions ignore it.</summary>
    private void RoundCorners()
    {
        int round = DwmwcpRound;
        _ = DwmSetWindowAttribute(new WindowInteropHelper(this).Handle, DwmwaWindowCornerPreference, ref round, sizeof(int));
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
}
