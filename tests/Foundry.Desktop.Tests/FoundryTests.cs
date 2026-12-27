using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Xml.Linq;
using WhiteLightRising.Foundry;

namespace Foundry.Desktop.Tests;

public class FoundryTests
{
    private static readonly TimeSpan _three = TimeSpan.FromSeconds(3);

    [Theory]
    [InlineData(1, 0, 0)]
    [InlineData(1, 1.5, 0.5)] // Loaded at once: paced over the minimum.
    [InlineData(0.25, 2, 0.25)] // Still loading: shown as it is.
    [InlineData(0.6, 30, 0.6)]
    [InlineData(1, 30, 1)]
    public void The_bar_shows_loading_no_faster_than_the_minimum_time(double loaded, double seconds, double shown) =>
        Assert.Equal(shown, SplashProgress.Shown(loaded, TimeSpan.FromSeconds(seconds), _three), 6);

    [Theory]
    [InlineData(true, 2.9, false)]
    [InlineData(true, 3, true)]
    [InlineData(false, 60, false)]
    public void It_stays_for_the_minimum_and_until_loading_ends(bool finished, double seconds, bool closes) =>
        Assert.Equal(closes, SplashProgress.MayClose(finished, TimeSpan.FromSeconds(seconds), _three));

    [Fact]
    public async Task Startup_runs_the_steps_in_order_and_lasts_the_minimum()
    {
        List<int> ran = [];
        Stopwatch clock = Stopwatch.StartNew();
        await OnUiThread(() => FoundryStartup.RunAsync(FoundryApp.Music, "1.0.0", [new("One", () => ran.Add(1)), new("Two", () => ran.Add(2))]));

        Assert.Equal([1, 2], ran);
        Assert.InRange(clock.Elapsed.TotalSeconds, 3, 15);
    }

    [Fact]
    public async Task A_failed_step_reaches_the_caller_without_waiting()
    {
        await Assert.ThrowsAsync<InvalidDataException>(() => OnUiThread(() => FoundryStartup.RunAsync(
            FoundryApp.Promo, "1.0.0", [new("Bad", () => throw new InvalidDataException())], TimeSpan.FromMinutes(5))));
    }

    [Fact]
    public void Both_palettes_define_the_same_keys() => Assert.Equal(Palette("Dark").Keys.Order(), Palette("Light").Keys.Order());

    [Theory]
    [InlineData("Dark")]
    [InlineData("Light")]
    public void Text_and_accents_are_readable(string theme)
    {
        Dictionary<string, Color> palette = Palette(theme);
        foreach (string surface in new[] { "WindowColor", "PanelColor" })
        {
            Assert.All(["TextColor", "MutedTextColor", "DangerColor", "WarningColor", "SuccessColor"], key => AssertReadable(palette[key], palette[surface], key));
            Assert.All(FoundryApp.All, app => AssertReadable(theme == "Dark" ? app.Accent : app.AccentOnLight, palette[surface], app.Id));
        }
    }

    [Theory]
    [InlineData(100, 100, true)]
    [InlineData(-1800, 50, true)] // On a second monitor to the left.
    [InlineData(-3000, 50, false)] // That monitor has gone.
    [InlineData(1900, 50, false)] // Too little left to take hold of.
    [InlineData(100, -300, false)] // The title bar is above the top.
    [InlineData(100, 1070, false)]
    public void A_window_goes_back_only_where_it_can_be_reached(double left, double top, bool reachable) =>
        Assert.Equal(reachable, new WindowPlacement(left, top, 1000, 700, false).IsReachable(new Rect(-1920, 0, 3840, 1080)));

    /// <summary>
    /// One test, because a process can have only one Application. It is never shut down, as no window can be
    /// made after that, on any thread, and the splash screen's tests may come next.
    /// </summary>
    [Fact]
    public Task Dialogs_open_in_both_themes_and_answer() => OnUiThread(() =>
    {
        _ = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        FoundryTheme.Initialize(FoundryApp.Music, ThemeChoice.Dark);

        Assert.Equal(SaveAnswer.Save, Answer(() => MessageDialog.AskToSave(null, "A"), "Save"));
        Assert.Equal(SaveAnswer.DontSave, Answer(() => MessageDialog.AskToSave(null, "A"), "Don't save"));
        Assert.Equal(SaveAnswer.Cancel, Answer(() => MessageDialog.AskToSave(null, "A"), "Cancel"));
        Assert.Equal(SaveAnswer.Cancel, Answer(() => MessageDialog.AskToSave(null, "A"), null));
        Assert.False(Answer(() => MessageDialog.Confirm(null, "Delete?", "Really?", "Delete"), null));
        Assert.Equal("Track 1", Answer(() => MessageDialog.Prompt(null, "Name", "Which?", "Track 1"), "OK"));
        Assert.Null(Answer(() => MessageDialog.Prompt(null, "Name", "Which?", "Track 1"), null));

        ThemeChoice? saved = null;
        SettingsOptions options = new(choice => saved = choice, _ => { }, [new("Own", _ => new CheckBox())], [new("Settings", @"C:\")]);
        Answer(() => { SettingsWindow.Show(null, options); return 0; }, null, window =>
            Descendants(window).OfType<RadioButton>().Single(r => Equals(r.Content, "Light")).IsChecked = true);
        Assert.Equal(ThemeChoice.Light, saved);
        Assert.False(FoundryTheme.IsDark);
        Answer(() => { AboutWindow.Show(null, FoundryApp.Music, "1.0.0", "Notices"); return 0; }, "Close");
        ConnectAgentOptions agents = new(new("test-foundry", @"C:\T.exe", ["--mcp"]), "About", "Example", CommandStaysPut: true);
        Answer(() => { ConnectAgentWindow.Show(null, agents); return 0; }, "Close", window =>
        {
            Assert.Contains(Descendants(window).OfType<TextBox>(), box => box.Text == "\"C:\\T.exe\" --mcp");
            Assert.DoesNotContain(Descendants(window).OfType<TextBlock>(), text => text.Text.Contains("press Update"));
        });

        TreeViewItem group = new() { Header = "Group", IsExpanded = true, Items = { new TreeViewItem { Header = "Layer" } } };
        ComboBox typed = new() { IsEditable = true, Text = "Segoe UI", ItemsSource = new[] { "Arial", "Segoe UI" } };
        ComboBox picked = new() { ItemsSource = new[] { "Arial", "Segoe UI" }, SelectedIndex = 1 };
        Window controls = new() { Content = new StackPanel { Children = { new TreeView { Items = { group } }, typed, picked } } };
        Answer(() => { controls.ShowDialog(); return 0; }, null, window =>
        {
            Assert.Equal(2, Descendants(window).OfType<ContentPresenter>().Count(c => c.Name == "PART_Header" && c.IsVisible));
            TextBox box = Assert.Single(Descendants(window).OfType<TextBox>(), b => b.IsVisible);
            Assert.Equal("Segoe UI", box.Text);
            box.Text = "Arial";
            Assert.Equal(("Arial", 0), (typed.Text, typed.SelectedIndex));
        });

        ScrollViewer tall = new() { Width = 100, Height = 100, Content = new Border { Width = 50, Height = 100_000 } };
        Answer(() => { new Window { Content = tall }.ShowDialog(); return 0; }, null, window =>
            Assert.Contains(Descendants(window).OfType<System.Windows.Controls.Primitives.Thumb>(), thumb => thumb.IsVisible && thumb.ActualHeight >= 20));

        Window placed = new() { WindowStartupLocation = WindowStartupLocation.CenterScreen, MinWidth = 300 };
        new WindowPlacement(double.NaN, 0, 200, 400, true).ApplyTo(placed);
        Assert.Equal((300, 400, WindowState.Maximized), (placed.Width, placed.Height, placed.WindowState));
        Assert.Equal(WindowStartupLocation.CenterScreen, placed.WindowStartupLocation);
        return Task.CompletedTask;
    }, keep: true);

    /// <summary>Opens a dialog, then presses the button named, or closes it if there is none.</summary>
    private static T Answer<T>(Func<T> open, string? button, Action<Window>? first = null)
    {
        Exception? failure = null;
        System.Windows.Threading.Dispatcher.CurrentDispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle, () =>
        {
            Window window = Application.Current.Windows.OfType<Window>().Single(w => w.IsVisible);
            try
            {
                first?.Invoke(window);
                if (button is not null)
                {
                    Descendants(window).OfType<Button>().Single(b => Equals(b.Content, button))
                        .RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                }
            }
            catch (Exception exception)
            {
                failure = exception;
            }

            if (window.IsVisible) window.Close();
        });
        T answer = open();
        Assert.Null(failure);
        return answer;
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(root, i);
            yield return child;
            foreach (DependencyObject below in Descendants(child)) yield return below;
        }
    }

    private static void AssertReadable(Color text, Color surface, string what)
    {
        double a = Luminance(text), b = Luminance(surface);
        double contrast = (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
        Assert.True(contrast >= 4.5, $"{what} on {surface}: {contrast:0.00}, needs 4.5");
    }

    private static double Luminance(Color c)
    {
        return 0.2126 * Linear(c.R) + 0.7152 * Linear(c.G) + 0.0722 * Linear(c.B);
        static double Linear(byte v) => v / 255.0 is var s && s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
    }

    private static Dictionary<string, Color> Palette(string theme, [CallerFilePath] string here = "")
    {
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        string file = Path.Combine(Path.GetDirectoryName(here)!, "../../src/Foundry.Desktop/Themes", theme + ".xaml");
        return XDocument.Load(file).Root!.Elements().Where(e => e.Name.LocalName == "Color")
            .ToDictionary(e => (string)e.Attribute(x + "Key")!, e => (Color)ColorConverter.ConvertFromString(e.Value));
    }

    private static Task OnUiThread(Func<Task> run, bool keep = false)
    {
        TaskCompletionSource done = new();
        Thread thread = new(() =>
        {
            var dispatcher = System.Windows.Threading.Dispatcher.CurrentDispatcher;
            SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext(dispatcher));
            _ = System.IO.Packaging.PackUriHelper.UriSchemePack; // Registers pack: URIs, which Application does in an app.
            dispatcher.BeginInvoke(async () =>
            {
                try { await run(); done.SetResult(); }
                catch (Exception e) { done.SetException(e); }
                finally { if (!keep) dispatcher.InvokeShutdown(); }
            });
            System.Windows.Threading.Dispatcher.Run();
        });
        thread.IsBackground = true;
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return done.Task;
    }
}
