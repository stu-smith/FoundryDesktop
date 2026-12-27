using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace WhiteLightRising.Foundry;

/// <summary>A section of the app's own in the settings window.</summary>
/// <param name="Content">Made when the window is, and given it, to own any dialog the section opens. It saves changes as they are made.</param>
public sealed record SettingsSection(string Heading, Func<Window, UIElement> Content);

/// <summary>A folder listed in the settings window, as a link that opens it.</summary>
public sealed record SettingsFolder(string Name, string Path);

/// <param name="ThemeChanged">Saves the theme. The window has already applied it.</param>
/// <param name="ConnectAgent">Opens the app's window for connecting an AI agent, owned by the window given.</param>
/// <param name="Sections">The app's own, shown after Appearance.</param>
public sealed record SettingsOptions(
    Action<ThemeChoice> ThemeChanged,
    Action<Window> ConnectAgent,
    IReadOnlyList<SettingsSection> Sections,
    IReadOnlyList<SettingsFolder> Folders);

/// <summary>
/// The one settings window: Appearance, the app's own sections, AI agents, Folders. Changes apply as
/// they are made, so there is nothing to save or cancel, only Close.
/// </summary>
public sealed class SettingsWindow : Window
{
    private SettingsWindow(Window? owner, SettingsOptions options)
    {
        Title = "Settings";
        Parts.SetUp(this, owner, 520);

        StackPanel sections = new() { Margin = new Thickness(24, 20, 24, 8) };
        Add(sections, "APPEARANCE", Appearance(options.ThemeChanged));
        foreach (SettingsSection section in options.Sections) Add(sections, section.Heading.ToUpperInvariant(), section.Content(this));
        Add(sections, "AI AGENTS", Agents(options.ConnectAgent));
        Add(sections, "FOLDERS", Folders(options.Folders));

        Button close = Parts.Button("Close", Close, accent: true);
        close.IsDefault = true;
        close.HorizontalAlignment = HorizontalAlignment.Right;
        close.Margin = new Thickness(24, 12, 24, 20);

        DockPanel layout = new();
        layout.Children.Add(Parts.Docked(close, Dock.Bottom));
        layout.Children.Add(new ScrollViewer { Content = sections, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        Content = layout;
    }

    public static void Show(Window? owner, SettingsOptions options) => new SettingsWindow(owner, options).ShowDialog();

    private static void Add(StackPanel panel, string heading, UIElement content)
    {
        TextBlock title = Parts.Section(heading);
        title.Margin = new Thickness(0, panel.Children.Count == 0 ? 0 : 24, 0, 8);
        panel.Children.Add(title);
        panel.Children.Add(content);
    }

    private static StackPanel Appearance(Action<ThemeChoice> changed)
    {
        UniformGrid choices = new() { Columns = 3 };
        foreach (ThemeChoice choice in new[] { ThemeChoice.System, ThemeChoice.Light, ThemeChoice.Dark })
        {
            RadioButton segment = new() { Content = choice.ToString(), GroupName = "Theme", IsChecked = FoundryTheme.Choice == choice };
            segment.SetResourceReference(StyleProperty, "SegmentRadio");
            AutomationProperties.SetName(segment, $"{choice} theme");
            segment.Checked += (_, _) =>
            {
                FoundryTheme.Apply(choice);
                changed(choice);
            };
            choices.Children.Add(segment);
        }

        Border frame = new() { CornerRadius = new CornerRadius(6), Padding = new Thickness(3), BorderThickness = new Thickness(1), Child = choices };
        frame.SetResourceReference(Border.BackgroundProperty, "InputBrush");
        frame.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");

        StackPanel panel = new();
        panel.Children.Add(frame);
        panel.Children.Add(Note("System follows the app mode chosen in Windows settings, and changes when it does."));
        return panel;
    }

    private StackPanel Agents(Action<Window> connect)
    {
        Button button = Parts.Button("Connect an AI agent…", () => connect(this));
        button.HorizontalAlignment = HorizontalAlignment.Left;
        TextBlock note = Note("Let Claude Code, Claude Desktop or another agent work with this app.");
        note.Margin = new Thickness(0, 0, 0, 8);

        StackPanel panel = new();
        panel.Children.Add(note);
        panel.Children.Add(button);
        return panel;
    }

    private static StackPanel Folders(IReadOnlyList<SettingsFolder> folders)
    {
        StackPanel panel = new();
        foreach (SettingsFolder folder in folders)
        {
            TextBlock name = Parts.Muted(folder.Name, 12);
            name.Margin = new Thickness(0, panel.Children.Count == 0 ? 0 : 8, 0, 2);
            panel.Children.Add(name);
            panel.Children.Add(Parts.Link(folder.Path, folder.Path));
        }

        return panel;
    }

    private static TextBlock Note(string text)
    {
        TextBlock note = Parts.Muted(text, 12);
        note.TextWrapping = TextWrapping.Wrap;
        note.Margin = new Thickness(0, 8, 0, 0);
        return note;
    }
}
