using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;

namespace WhiteLightRising.Foundry;

/// <summary>What the user picked on the launch screen.</summary>
public enum LaunchAction
{
    BlankProject,
    ExampleProject,

    /// <summary>Pick a project file from disk.</summary>
    OpenProject,

    /// <summary>Open the project at <see cref="LaunchChoice.Path"/>.</summary>
    RecentProject,

    /// <summary>Open the window that connects agents to the app's MCP server, then come back to these choices.</summary>
    ConnectAgent,
}

/// <summary><see cref="Path"/> is set only for <see cref="LaunchAction.RecentProject"/>.</summary>
public sealed record LaunchChoice(LaunchAction Action, string? Path = null);

/// <summary>The words that differ between apps; the choices and their order do not.</summary>
/// <param name="Blank">What a blank project holds.</param>
/// <param name="Example">What the example project shows.</param>
/// <param name="Extension">The project file's extension, with its dot.</param>
/// <param name="Agent">What an agent can do with the app.</param>
/// <param name="Recent">Newest first. Those whose file has gone are left out, but should stay in the app's list in case a drive comes back.</param>
public sealed record LaunchOptions(string Blank, string Example, string Extension, string Agent, IReadOnlyList<string> Recent);

/// <summary>
/// The "how do you want to start?" screen, shown once when an app opens without a file. Closing it
/// counts as choosing a blank project, so nobody ends up in an app with no project.
/// </summary>
public sealed class LaunchDialog : Window
{
    private LaunchChoice _choice = new(LaunchAction.BlankProject);

    private LaunchDialog(FoundryApp app, LaunchOptions options)
    {
        Title = app.Name;
        Icon = FoundryResources.Image(app.IconUri);
        Width = 760;
        Height = 540;
        ResizeMode = ResizeMode.NoResize;
        UseLayoutRounding = true;
        SetResourceReference(BackgroundProperty, "WindowBrush");
        WindowFrame.Apply(this);

        DockPanel layout = new() { Margin = new Thickness(28, 24, 28, 20) };
        layout.Children.Add(Parts.Docked(Heading(app), Dock.Top));
        layout.Children.Add(Parts.Docked(Suite(app), Dock.Bottom));

        Grid columns = new();
        columns.ColumnDefinitions.Add(new ColumnDefinition());
        columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(22) });
        columns.ColumnDefinitions.Add(new ColumnDefinition());
        columns.Children.Add(Start(options));
        UIElement recent = Recent(options.Recent);
        Grid.SetColumn(recent, 2);
        columns.Children.Add(recent);
        layout.Children.Add(columns);
        Content = layout;
    }

    /// <summary>Shows the screen once. Most apps want <see cref="Run"/>, which comes back to it when needed.</summary>
    public static LaunchChoice Show(Window? owner, FoundryApp app, LaunchOptions options)
    {
        LaunchDialog dialog = new(app, options);
        Parts.Own(dialog, owner);
        dialog.ShowDialog();
        return dialog._choice;
    }

    /// <summary>
    /// Keeps asking until <paramref name="open"/> returns true, so that backing out of the file
    /// picker, a project that will not load, or closing the agent window returns to the choices.
    /// </summary>
    /// <param name="options">Asked for each time, since opening a project can change the recent list.</param>
    public static void Run(Window? owner, FoundryApp app, Func<LaunchOptions> options, Func<LaunchChoice, bool> open)
    {
        while (!open(Show(owner, app, options())))
        {
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key == Key.Escape) Close();
    }

    private static StackPanel Heading(FoundryApp app)
    {
        StackPanel words = new() { VerticalAlignment = VerticalAlignment.Center };
        words.Children.Add(Parts.Title(app.Name, 24));
        words.Children.Add(Parts.Muted("How would you like to start?", 13));

        StackPanel heading = new() { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 20) };
        heading.Children.Add(Parts.AppIcon(app, 48, 14));
        heading.Children.Add(words);
        return heading;
    }

    private StackPanel Start(LaunchOptions options)
    {
        StackPanel panel = new();
        panel.Children.Add(Parts.Section("START"));
        panel.Children.Add(Card("Blank project", options.Blank, new(LaunchAction.BlankProject), isDefault: true));
        panel.Children.Add(Card("Example project", options.Example, new(LaunchAction.ExampleProject)));
        panel.Children.Add(Card("Open a project…", $"Browse for a {options.Extension} file.", new(LaunchAction.OpenProject)));

        TextBlock agents = Parts.Section("AI AGENTS");
        agents.Margin = new Thickness(2, 10, 0, 7);
        panel.Children.Add(agents);
        panel.Children.Add(Card("Connect an AI agent…", options.Agent, new(LaunchAction.ConnectAgent)));
        return panel;
    }

    private DockPanel Recent(IReadOnlyList<string> recent)
    {
        DockPanel panel = new();
        panel.Children.Add(Parts.Docked(Parts.Section("OPEN RECENT"), Dock.Top));

        StackPanel items = new();
        foreach (string path in recent.Where(File.Exists))
        {
            string folder = Path.GetDirectoryName(path) is { Length: > 0 } parent ? parent : path;
            items.Children.Add(Card(Path.GetFileNameWithoutExtension(path), folder, new(LaunchAction.RecentProject, path), tooltip: path));
        }

        if (items.Children.Count == 0)
        {
            TextBlock none = Parts.Muted("Projects you open or save will be listed here.", 12);
            none.VerticalAlignment = VerticalAlignment.Top;
            panel.Children.Add(none);
            return panel;
        }

        panel.Children.Add(new ScrollViewer
        {
            Content = items,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        });
        return panel;
    }

    /// <summary>The four apps in a row, this one at full strength.</summary>
    private static StackPanel Suite(FoundryApp app)
    {
        StackPanel row = new() { Orientation = Orientation.Horizontal, Margin = new Thickness(2, 14, 0, 0) };
        foreach (FoundryApp each in FoundryApp.All)
        {
            Image icon = Parts.AppIcon(each, 22, 7);
            icon.ToolTip = each.Name;
            if (each != app) icon.Opacity = 0.45;
            row.Children.Add(icon);
        }

        TextBlock words = Parts.Muted($"Part of the {FoundryApp.SuiteName}", 12);
        words.VerticalAlignment = VerticalAlignment.Center;
        words.Margin = new Thickness(5, 0, 0, 0);
        row.Children.Add(words);
        return row;
    }

    private Button Card(string title, string description, LaunchChoice choice, bool isDefault = false, string? tooltip = null)
    {
        TextBlock detail = Parts.Muted(description, 12);
        detail.TextTrimming = TextTrimming.CharacterEllipsis;
        detail.Margin = new Thickness(0, 2, 0, 0);

        StackPanel content = new();
        content.Children.Add(new TextBlock { Text = title, FontSize = 13.5, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
        content.Children.Add(detail);

        Button card = new() { Content = content, Margin = new Thickness(0, 0, 0, 7), ToolTip = tooltip ?? description };
        card.SetResourceReference(StyleProperty, "CardButton");
        AutomationProperties.SetName(card, title);
        AutomationProperties.SetHelpText(card, description);
        if (isDefault) Loaded += (_, _) => card.Focus();

        card.Click += (_, _) =>
        {
            _choice = choice;
            Close();
        };
        return card;
    }
}
