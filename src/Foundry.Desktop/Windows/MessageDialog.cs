using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace WhiteLightRising.Foundry;

/// <summary>The answer to "save changes?".</summary>
public enum SaveAnswer
{
    Cancel,
    Save,
    DontSave,
}

/// <summary>
/// Themed messages, in place of <see cref="MessageBox"/>. They need the theme, so an error before
/// <see cref="FoundryTheme.Initialize"/> still has to use a MessageBox.
/// </summary>
public static class MessageDialog
{
    /// <summary>
    /// Shows a message. The first button is the main one, pressed by Enter; the last is pressed by Escape,
    /// so with a choice it should be the one that changes nothing.
    /// </summary>
    /// <returns>The index of the button pressed; that of the last one if the dialog was closed.</returns>
    public static int Show(Window? owner, string title, string message, params string[] buttons)
    {
        if (buttons.Length == 0) buttons = ["OK"];
        return Build(owner, title, message, null, buttons) is var pressed && pressed >= 0 ? pressed : buttons.Length - 1;
    }

    public static void ShowError(Window? owner, string title, string message) => Show(owner, title, message, "OK");

    /// <summary>Asks a yes-or-no question whose main button does something, such as "Delete".</summary>
    public static bool Confirm(Window? owner, string title, string message, string action) =>
        Show(owner, title, message, action, "Cancel") == 0;

    /// <summary>Asks what to do with changes before they would be lost. Closing the dialog cancels.</summary>
    public static SaveAnswer AskToSave(Window? owner, string projectName) =>
        Show(owner, "Save changes?", $"“{projectName}” has changes that have not been saved.", "Save", "Don't save", "Cancel") switch
        {
            0 => SaveAnswer.Save,
            1 => SaveAnswer.DontSave,
            _ => SaveAnswer.Cancel,
        };

    /// <summary>Asks for text; null if cancelled.</summary>
    /// <param name="multiline">For several lines: a taller box, in which Enter starts a new line and Ctrl+Enter accepts.</param>
    public static string? Prompt(Window? owner, string title, string message, string initial = "", bool multiline = false)
    {
        TextBox box = new() { Text = initial, MinHeight = 26, Margin = new Thickness(0, 14, 0, 0) };
        if (multiline)
        {
            box.AcceptsReturn = true;
            box.TextWrapping = TextWrapping.Wrap;
            box.Height = 160;
            box.VerticalContentAlignment = VerticalAlignment.Top;
            box.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        }

        box.Loaded += (_, _) =>
        {
            box.Focus();
            box.SelectAll();
        };
        return Build(owner, title, message, box, ["OK", "Cancel"]) == 0 ? box.Text : null;
    }

    /// <summary>Shows text to read or copy, such as a command, a log or licences.</summary>
    public static void ShowText(Window? owner, string title, string message, string text, double height = 280, double width = 640)
    {
        TextBox box = new()
        {
            Text = text,
            IsReadOnly = true,
            TextWrapping = TextWrapping.Wrap,
            FontFamily = new FontFamily("Cascadia Mono, Consolas"),
            FontSize = 11,
            Height = height,
            VerticalContentAlignment = VerticalAlignment.Top,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Margin = new Thickness(0, 14, 0, 0),
        };
        Build(owner, title, message, box, ["Close"], ("Copy", () => Copy(text)), width);
    }

    private static void Copy(string text)
    {
        try
        {
            Clipboard.SetText(text);
        }
        catch (COMException)
        {
            // Another program has the clipboard open. The text can still be selected and copied by hand.
        }
    }

    private static int Build(Window? owner, string title, string message, TextBox? box, string[] buttons, (string Text, Action Do)? extra = null, double wideWidth = 640)
    {
        int pressed = -1;
        Window dialog = new() { Title = title };
        bool wide = box is { IsReadOnly: true } or { AcceptsReturn: true } || message.Length > 400;
        Parts.SetUp(dialog, owner, wide ? wideWidth : 460);

        StackPanel row = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 20, 0, 0) };
        if (extra is { } more)
        {
            row.Children.Add(Parts.Button(more.Text, more.Do));
        }

        for (int i = 0; i < buttons.Length; i++)
        {
            int index = i;
            Button button = Parts.Button(buttons[i], () =>
            {
                pressed = index;
                dialog.Close();
            }, accent: i == 0);
            button.IsDefault = i == 0;
            button.IsCancel = i == buttons.Length - 1;
            if (row.Children.Count > 0) button.Margin = new Thickness(8, 0, 0, 0);
            if (i == 0 && box is null) button.Loaded += (_, _) => button.Focus();
            row.Children.Add(button);
        }

        TextBlock heading = new() { Text = title, FontSize = 16, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) };
        TextBlock words = new() { Text = message, TextWrapping = TextWrapping.Wrap, FontSize = 12.5, LineHeight = 19 };

        DockPanel layout = new() { Margin = new Thickness(24, 20, 24, 20) };
        layout.Children.Add(Parts.Docked(heading, Dock.Top));
        layout.Children.Add(Parts.Docked(row, Dock.Bottom));
        if (box is not null) layout.Children.Add(Parts.Docked(box, Dock.Bottom));
        layout.Children.Add(new ScrollViewer { Content = words, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        dialog.Content = layout;
        if (box is { AcceptsReturn: true })
        {
            box.PreviewKeyDown += (_, e) =>
            {
                if (e.Key != Key.Enter || Keyboard.Modifiers != ModifierKeys.Control) return;
                e.Handled = true;
                pressed = 0;
                dialog.Close();
            };
        }

        dialog.ShowDialog();
        return pressed;
    }
}
