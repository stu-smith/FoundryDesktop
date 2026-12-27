using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;

namespace WhiteLightRising.Foundry;

/// <summary>What the suite's own windows are built from.</summary>
internal static class Parts
{
    /// <summary>Sets what every dialog has in common: theme, frame, owner, a fixed size and Escape to close.</summary>
    public static void SetUp(Window dialog, Window? owner, double width)
    {
        dialog.Width = width;
        dialog.SizeToContent = SizeToContent.Height;
        dialog.MaxHeight = SystemParameters.WorkArea.Height * 0.9;
        dialog.ResizeMode = ResizeMode.NoResize;
        dialog.UseLayoutRounding = true;
        dialog.SetResourceReference(Control.BackgroundProperty, "PanelBrush");
        dialog.SetResourceReference(Control.ForegroundProperty, "TextBrush");
        WindowFrame.Apply(dialog);
        Own(dialog, owner);
        dialog.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape) return;
            e.Handled = true;
            dialog.Close();
        };
    }

    /// <summary>Centres the dialog on its owner, or on the screen if there is no window yet to own it.</summary>
    public static void Own(Window dialog, Window? owner)
    {
        bool owned = owner is { IsLoaded: true };
        if (owned) dialog.Owner = owner;
        dialog.WindowStartupLocation = owned ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen;
        dialog.ShowInTaskbar = !owned;
    }

    public static Image AppIcon(FoundryApp app, double size, double gap)
    {
        Image icon = new() { Source = FoundryResources.Image(app.IconUri), Width = size, Height = size, Margin = new Thickness(0, 0, gap, 0) };
        RenderOptions.SetBitmapScalingMode(icon, BitmapScalingMode.HighQuality);
        return icon;
    }

    public static TextBlock Section(string text)
    {
        TextBlock heading = Muted(text, 11);
        heading.FontWeight = FontWeights.SemiBold;
        heading.Margin = new Thickness(2, 0, 0, 7);
        return heading;
    }

    public static TextBlock Muted(string text, double size)
    {
        TextBlock block = new() { Text = text, FontSize = size };
        block.SetResourceReference(TextBlock.ForegroundProperty, "MutedTextBrush");
        return block;
    }

    /// <summary>The app's name, large, in the face the splash screen uses.</summary>
    public static TextBlock Title(string text, double size) =>
        new() { Text = text, FontSize = size, FontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI") };

    public static Button Button(string text, Action click, bool accent = false)
    {
        Button button = new() { Content = text, MinWidth = 84, MinHeight = 26 };
        if (accent) button.SetResourceReference(FrameworkElement.StyleProperty, "AccentButton");
        button.Click += (_, _) => click();
        return button;
    }

    /// <summary>A link to a web page, or to a folder, which is made first if it does not exist yet.</summary>
    public static TextBlock Link(string text, string target)
    {
        Hyperlink link = new(new Run(text)) { ToolTip = target };
        link.Click += (_, _) => Open(Window.GetWindow(link), target);
        return new TextBlock(link) { TextWrapping = TextWrapping.Wrap };
    }

    public static void Open(Window? owner, string target)
    {
        try
        {
            if (Path.IsPathFullyQualified(target)) Directory.CreateDirectory(target);
            Process.Start(new ProcessStartInfo(target) { UseShellExecute = true })?.Dispose();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
                                              or System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            MessageDialog.ShowError(owner, "That could not be opened", $"{target}\n\n{exception.Message}");
        }
    }

    public static T Docked<T>(T element, Dock dock) where T : UIElement
    {
        DockPanel.SetDock(element, dock);
        return element;
    }
}
