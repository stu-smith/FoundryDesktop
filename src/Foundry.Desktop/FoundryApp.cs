using System.Windows.Media;

namespace WhiteLightRising.Foundry;

/// <summary>
/// One app of the suite: what it is called and the accent that tells it apart. Everything else
/// about how the apps look is shared.
/// </summary>
/// <param name="Id">The app's short name, which is also its icon's file name.</param>
/// <param name="Name">The name as shown to people, always as two words.</param>
/// <param name="Tagline">What the app makes, in a few words, for the splash screen.</param>
/// <param name="Accent">The accent on dark surfaces, including the splash screen.</param>
/// <param name="AccentOnLight">The accent on light surfaces: darker, to stay readable as text.</param>
public sealed record FoundryApp(string Id, string Name, string Tagline, Color Accent, Color AccentOnLight)
{
    /// <summary>What the four apps are sold as together.</summary>
    public const string SuiteName = "Foundry Suite";

    public static FoundryApp Promo { get; } = new(
        "promo", "Promo Foundry", "Promotional images and video", Rgb(0xFF8A4C), Rgb(0xB8430F));

    public static FoundryApp Music { get; } = new(
        "music", "Music Foundry", "Background music that fits the cut", Rgb(0xE07BE0), Rgb(0xA02CA6));

    public static FoundryApp Narration { get; } = new(
        "narration", "Narration Foundry", "Natural, directed voice-over", Rgb(0x7B93FF), Rgb(0x3F5BE0));

    public static FoundryApp SoundFx { get; } = new(
        "soundfx", "SoundFX Foundry", "Sound effects from node graphs", Rgb(0x4FC3F7), Rgb(0x086A9E));

    /// <summary>The suite, in the order the apps are always listed.</summary>
    public static IReadOnlyList<FoundryApp> All { get; } = [Promo, Music, Narration, SoundFx];

    internal Uri IconUri => FoundryResources.Uri($"Assets/Icons/{Id}.png");

    private static Color Rgb(int rgb) => Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
}
