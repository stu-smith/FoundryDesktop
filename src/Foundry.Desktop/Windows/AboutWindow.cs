using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace WhiteLightRising.Foundry;

/// <summary>What the app is, its version, and the other three apps, each a link to its page on the website.</summary>
public static class AboutWindow
{
    internal const string Website = "https://whitelightrising.com";

    /// <param name="notices">Credits and licences to show at the press of a button; null if the app has none to show.</param>
    public static void Show(Window? owner, FoundryApp app, string version, string? notices = null)
    {
        Window window = new() { Title = $"About {app.Name}" };
        Parts.SetUp(window, owner, 500);

        StackPanel words = new() { VerticalAlignment = VerticalAlignment.Center };
        words.Children.Add(Parts.Title(app.Name, 24));
        words.Children.Add(Parts.Muted(app.Tagline, 13));
        TextBlock number = Parts.Muted($"Version {version}", 12);
        number.Margin = new Thickness(0, 4, 0, 0);
        words.Children.Add(number);

        StackPanel heading = new() { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 22) };
        heading.Children.Add(Parts.AppIcon(app, 64, 16));
        heading.Children.Add(words);

        UniformGrid apps = new() { Columns = 2, Margin = new Thickness(-3, 0, -3, 0) };
        foreach (FoundryApp each in FoundryApp.All) apps.Children.Add(Card(window, each, each == app));

        DockPanel row = new() { Margin = new Thickness(0, 18, 0, 0), LastChildFill = false };
        TextBlock site = Parts.Link("whitelightrising.com", Website);
        site.VerticalAlignment = VerticalAlignment.Center;
        row.Children.Add(Parts.Docked(site, Dock.Left));
        Button close = Parts.Button("Close", window.Close, accent: true);
        close.IsDefault = true;
        row.Children.Add(Parts.Docked(close, Dock.Right));
        if (notices is not null)
        {
            Button credits = Parts.Button("Credits and licences", () => MessageDialog.ShowText(window, "Credits and licences", $"What {app.Name} is made with.", notices));
            credits.Margin = new Thickness(0, 0, 8, 0);
            row.Children.Add(Parts.Docked(credits, Dock.Right));
        }

        StackPanel layout = new() { Margin = new Thickness(24, 22, 24, 20) };
        layout.Children.Add(heading);
        layout.Children.Add(Parts.Section($"THE {FoundryApp.SuiteName.ToUpperInvariant()}"));
        layout.Children.Add(apps);
        layout.Children.Add(row);
        window.Content = layout;
        window.ShowDialog();
    }

    private static Button Card(Window window, FoundryApp app, bool isThis)
    {
        TextBlock name = new() { Text = app.Name, FontWeight = isThis ? FontWeights.SemiBold : FontWeights.Normal, VerticalAlignment = VerticalAlignment.Center };
        StackPanel content = new() { Orientation = Orientation.Horizontal };
        content.Children.Add(Parts.AppIcon(app, 24, 9));
        content.Children.Add(name);

        Button card = new() { Content = content, Margin = new Thickness(3), ToolTip = app.Tagline };
        card.SetResourceReference(FrameworkElement.StyleProperty, "CardButton");
        AutomationProperties.SetName(card, $"{app.Name} on the website");
        card.Click += (_, _) => Parts.Open(window, $"{Website}/products/{app.Id}-foundry");
        return card;
    }
}
