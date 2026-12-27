using System.Windows.Media.Imaging;

namespace WhiteLightRising.Foundry;

internal static class FoundryResources
{
    public static Uri Uri(string path) => new($"pack://application:,,,/Foundry.Desktop;component/{path}", UriKind.Absolute);

    /// <summary>Loads a picture frozen, so that it can be made on one thread and shown on another.</summary>
    public static BitmapImage Image(Uri uri)
    {
        BitmapImage image = new();
        image.BeginInit();
        image.UriSource = uri;
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.EndInit();
        image.Freeze();
        return image;
    }
}
