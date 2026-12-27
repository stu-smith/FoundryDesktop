using System.Windows;
using System.Windows.Controls;
using WhiteLightRising.Foundry;

namespace Foundry.Gallery;

/// <summary>
/// Opens the way a real app does — splash screen, window, launch screen — as any of the four:
/// <c>dotnet run --project samples/Foundry.Gallery -- music light</c>.
/// </summary>
public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        FoundryApp app = FoundryApp.All.FirstOrDefault(a => args.Contains(a.Id)) ?? FoundryApp.Promo;
        ThemeChoice theme = args.Contains("light") ? ThemeChoice.Light : args.Contains("dark") ? ThemeChoice.Dark : ThemeChoice.System;

        Application application = new() { ShutdownMode = ShutdownMode.OnMainWindowClose };
        application.Startup += async (_, _) =>
        {
            try
            {
                FoundryTheme.Initialize(app, theme);
                Window window = null!;
                await FoundryStartup.RunAsync(app, "0.1.0",
                [
                    new("Loading settings…", () => { }),
                    new("Building the window…", () => window = MainWindow(app)),
                    new("Pretending to load…", async progress =>
                    {
                        for (int i = 1; i <= 10; i++)
                        {
                            await Task.Delay(args.Contains("slow") ? 500 : 50);
                            progress.Report(i / 10.0);
                        }
                    }, 3),
                ]);

                application.MainWindow = window;
                window.Show();
                window.Activate();
                LaunchDialog.Run(window, app, () => new(
                    "One empty document.", "A finished piece to pull apart.", ".example",
                    "Let Claude Code or Claude Desktop work here.", args.Where(System.IO.File.Exists).ToList()),
                    choice =>
                    {
                        window.Title = $"{choice.Action} — {app.Name}";
                        return choice.Action is not (LaunchAction.ConnectAgent or LaunchAction.OpenProject);
                    });
            }
            catch (Exception exception)
            {
                MessageBox.Show(exception.ToString(), app.Name, MessageBoxButton.OK, MessageBoxImage.Error);
                application.Shutdown(1);
            }
        };
        return application.Run();
    }

    private static Window MainWindow(FoundryApp app)
    {
        Window window = null!;
        StackPanel body = new() { Margin = new Thickness(24) };
        void Demo(string name, Action open)
        {
            Button button = new() { Content = name, Margin = new Thickness(0, 0, 0, 8), Width = 200, HorizontalAlignment = HorizontalAlignment.Left };
            button.Click += (_, _) => open();
            body.Children.Add(button);
        }

        void Agent(Window owner) => ConnectAgentWindow.Show(owner, new ConnectAgentOptions(
            new McpServerEntry("foundry-gallery", Environment.ProcessPath!, ["--mcp"]),
            $"An agent such as Claude Code can work with {app.Name}.", "Use foundry-gallery to make something."));

        Demo("Settings", () => SettingsWindow.Show(window, new SettingsOptions(_ => { }, Agent,
            [new SettingsSection("An app's own", _ => new CheckBox { Content = "Something only this app has" })],
            [new SettingsFolder("Settings", System.IO.Path.GetTempPath())])));
        Demo("Connect an AI agent", () => Agent(window));
        Demo("About", () => AboutWindow.Show(window, app, "0.1.0", "Nothing here is anyone else's."));
        Demo("Save changes", () => window.Title = MessageDialog.AskToSave(window, "Untitled").ToString());
        Demo("Long message", () => MessageDialog.Show(window, "How it works", string.Join("\n", Enumerable.Repeat("• A line long enough to need wrapping when it is shown in a dialog, as the help in these apps is.", 30))));
        Demo("Prompt", () => window.Title = MessageDialog.Prompt(window, "Rename track", "What should it be called?", "Track 1") ?? "(cancelled)");

        RadioButton one = new() { Content = "One", IsChecked = true, Margin = new Thickness(0, 8, 0, 4) };
        body.Children.Add(one);
        body.Children.Add(new RadioButton { Content = "Two" });
        body.Children.Add(new ProgressBar { Value = 40, Width = 200, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 12, 0, 0) });

        StackPanel bar = new() { Orientation = Orientation.Horizontal, Margin = new Thickness(8, 5, 8, 5) };
        string?[] glyphs = [FoundryIcons.New, FoundryIcons.Open, FoundryIcons.Save, null, FoundryIcons.Undo, FoundryIcons.Redo, null, FoundryIcons.Play, FoundryIcons.Stop, null, FoundryIcons.Export, FoundryIcons.Agent, FoundryIcons.Settings];
        foreach (string? glyph in glyphs)
        {
            FrameworkElement item;
            if (glyph is null)
            {
                item = new Border();
                item.SetResourceReference(FrameworkElement.StyleProperty, "ToolDivider");
            }
            else
            {
                TextBlock icon = new() { Text = glyph };
                icon.SetResourceReference(FrameworkElement.StyleProperty, "ToolIcon");
                item = new Button { Content = icon, IsEnabled = glyph != FoundryIcons.Redo };
                item.SetResourceReference(FrameworkElement.StyleProperty, "ToolButton");
            }

            bar.Children.Add(item);
        }

        Border toolbar = new() { Child = bar, BorderThickness = new Thickness(0, 1, 0, 1) };
        toolbar.SetResourceReference(Border.BackgroundProperty, "PanelBrush");
        toolbar.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
        DockPanel.SetDock(toolbar, Dock.Top);
        DockPanel layout = new();
        layout.Children.Add(toolbar);
        layout.Children.Add(body);

        window = new() { Title = app.Name, Width = 1100, Height = 760, WindowStartupLocation = WindowStartupLocation.CenterScreen, Content = layout };
        window.SetResourceReference(Control.BackgroundProperty, "WindowBrush");
        WindowFrame.Apply(window);
        return window;
    }
}
