using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;

namespace WhiteLightRising.Foundry;

/// <summary>What the user picked in Settings; <see cref="System"/> follows the Windows app mode.</summary>
public enum ThemeChoice
{
    System,
    Light,
    Dark,
}

/// <summary>
/// Owns the shared dictionaries in <c>Application.Resources</c>: the palette, the app's accent, the
/// app's own palette if it has one, and the control styles. Styles reach colours through
/// DynamicResource, so a change of theme restyles open windows in place; anything painted in code
/// reads <see cref="Brush"/> and redraws on <see cref="Changed"/>.
/// </summary>
public static class FoundryTheme
{
    private const string PersonalizeKey = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

    private static readonly List<ResourceDictionary> _applied = [];
    private static FoundryApp? _app;
    private static Func<bool, Uri>? _appPalette;

    public static ThemeChoice Choice { get; private set; } = ThemeChoice.System;

    /// <summary>The palette in use, once <see cref="ThemeChoice.System"/> is resolved.</summary>
    public static bool IsDark { get; private set; } = true;

    /// <summary>Raised on the UI thread after the palette has been swapped.</summary>
    public static event EventHandler? Changed;

    /// <summary>Call once, in <c>OnStartup</c>, before any window or dialog is made.</summary>
    /// <param name="appPalette">
    /// Given whether the theme is dark, the app's own dictionary of extra colours (a piano roll's, a
    /// node graph's). It comes after the shared palette and may refer to it.
    /// </param>
    public static void Initialize(FoundryApp app, ThemeChoice choice, Func<bool, Uri>? appPalette = null)
    {
        if (_app is not null) throw new InvalidOperationException("The theme has already been initialized.");

        _app = app;
        _appPalette = appPalette;

        // For the app's lifetime, so the static event never needs unhooking.
        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
        Apply(choice);
    }

    public static void Apply(ThemeChoice choice)
    {
        if (_app is not { } app) throw new InvalidOperationException("Call FoundryTheme.Initialize first.");

        Choice = choice;
        bool dark = choice switch
        {
            ThemeChoice.Light => false,
            ThemeChoice.Dark => true,
            _ => SystemPrefersDark(),
        };
        if (_applied.Count > 0 && dark == IsDark) return;

        List<ResourceDictionary> next =
        [
            new() { Source = FoundryResources.Uri(dark ? "Themes/Dark.xaml" : "Themes/Light.xaml") },
            Accent(app, dark),
        ];
        if (_appPalette is not null) next.Add(new ResourceDictionary { Source = _appPalette(dark) });

        // The control styles do not change with the theme, so they are added once, after the palette.
        Collection<ResourceDictionary> merged = Application.Current.Resources.MergedDictionaries;
        if (_applied.Count == 0)
        {
            merged.Insert(0, new ResourceDictionary { Source = FoundryResources.Uri("Themes/Controls.xaml") });
            for (int i = 0; i < next.Count; i++) merged.Insert(i, next[i]);
        }
        else
        {
            // Replaced one for one, so no key is ever missing in between.
            for (int i = 0; i < next.Count; i++) merged[merged.IndexOf(_applied[i])] = next[i];
        }

        _applied.Clear();
        _applied.AddRange(next);
        IsDark = dark;

        foreach (Window window in Application.Current.Windows) WindowFrame.Apply(window);
        Changed?.Invoke(null, EventArgs.Empty);
    }

    /// <summary>A brush by key, for controls painted in code. A missing one is magenta, to be noticed.</summary>
    public static Brush Brush(string key) => Application.Current.TryFindResource(key) as Brush ?? Brushes.Magenta;

    private static ResourceDictionary Accent(FoundryApp app, bool dark)
    {
        Color accent = dark ? app.Accent : app.AccentOnLight;

        // AccentDim sits behind ordinary text (selected items, accent buttons), so it is the accent
        // mixed most of the way into the panel: deep on dark, a pale tint on light.
        Color dim = dark ? Mix(accent, Color.FromRgb(0x15, 0x1A, 0x2A), 0.42) : Mix(accent, Colors.White, 0.22);

        ResourceDictionary dictionary = [];
        Add("Accent", accent);
        Add("AccentDim", dim);
        Add("AccentSoft", Color.FromArgb(0x33, accent.R, accent.G, accent.B));
        Add("OnAccent", dark ? Color.FromRgb(0x08, 0x0C, 0x18) : Colors.White);
        return dictionary;

        void Add(string name, Color color)
        {
            SolidColorBrush brush = new(color);
            brush.Freeze();
            dictionary[name + "Color"] = color;
            dictionary[name + "Brush"] = brush;
        }
    }

    private static Color Mix(Color color, Color into, double amount) => Color.FromRgb(
        (byte)(into.R + (color.R - into.R) * amount),
        (byte)(into.G + (color.G - into.G) * amount),
        (byte)(into.B + (color.B - into.B) * amount));

    private static bool SystemPrefersDark()
    {
        try
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(PersonalizeKey);
            return key?.GetValue("AppsUseLightTheme") is int light && light == 0;
        }
        catch (Exception exception) when (exception is System.Security.SecurityException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category != UserPreferenceCategory.General) return;

        // SystemEvents may raise this on its own thread.
        Application.Current?.Dispatcher.BeginInvoke(() =>
        {
            if (Choice == ThemeChoice.System) Apply(ThemeChoice.System);
        });
    }
}
