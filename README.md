# Foundry Desktop

The look, splash screen, launch screen and common windows of the Foundry Suite: Promo Foundry, Music Foundry,
Narration Foundry and SoundFX Foundry. WPF on .NET 10, with no dependencies.

It is made for those four apps, and changes when they need it to. You are welcome to read it, learn from it or
use the code, but it names the four apps and shows their icons, so it is not a general-purpose toolkit.

| | |
| --- | --- |
| `FoundryApp` | The four apps: names, taglines, accents, icons |
| `FoundryTheme` | Light, dark or following Windows; the shared palette, the app's accent, the control styles |
| `WindowFrame` | Title bars that match the theme |
| `FoundryStartup`, `FoundrySplash` | The splash screen: real loading steps, up for at least five seconds |
| `LaunchDialog` | Blank project, example project, open, open recent, connect an AI agent |
| `SettingsWindow` | Appearance, the app's own sections, AI agents, folders; changes apply as they are made |
| `ConnectAgentWindow` | Adds the app's MCP server to Claude Code or Claude Desktop, updates or removes it; the command and JSON for other agents |
| `AboutWindow` | Version, the four apps with links to their pages, credits |
| `ContactPage` | Opens the website's contact page, for the Help menu |
| `MessageDialog` | Messages, confirm, save changes?, a line of text, text to copy; in place of `MessageBox` |
| `WindowPlacement` | A window's place and size for the settings file, put back only where it can be reached |
| `FoundryIcons` | The toolbar's glyphs, for the `ToolButton`, `ToolIcon` and `ToolDivider` styles |

## Using it

```xml
<PackageReference Include="WhiteLightRising.Foundry.Desktop" Version="0.3.1" />
```

```csharp
protected override async void OnStartup(StartupEventArgs e)
{
    base.OnStartup(e);
    try
    {
        FoundryTheme.Initialize(FoundryApp.Music, settings.Theme, dark => new Uri(/* the app's own colours */));
        MainWindow window = null!;
        await FoundryStartup.RunAsync(FoundryApp.Music, version,
        [
            new("Loading instruments…", _ => Task.Run(Instruments.Load), weight: 3),
            new("Opening the editor…", () => window = new MainWindow(settings)),
        ]);
        MainWindow = window;
        window.Show();
        window.Activate();
        // Then open the file from the command line, or LaunchDialog.Run(window, ...).
    }
    catch (Exception exception)
    {
        // Must shut down: with no window open, an exception handled and forgotten leaves a hidden process.
        MessageBox.Show(exception.Message, "Music Foundry", MessageBoxButton.OK, MessageBoxImage.Error);
        Shutdown(1);
    }
}
```

- `--mcp` and other windowless modes return from `Main` before any of this, so they never show a splash screen.
- The splash screen runs on its own thread, so it keeps moving while the UI thread builds the window.
- A file given on the command line gets the splash screen but skips the launch screen.

## Working on it

```sh
dotnet test Foundry.Desktop.slnx
dotnet run --project samples/Foundry.Gallery -- narration light   # promo, music, narration, soundfx; light, dark; slow
```

To try a change in an app before publishing it, set `FoundryDesktopSource` to your clone of this repository. The apps
then build against the source here instead of the package:

```sh
dotnet run --project src/NarrationFoundry.App -p:FoundryDesktopSource=C:/git/FoundryDesktop
```

As an environment variable it does the same for Visual Studio.

## Publishing a version

1. Change `<Version>` in `src/Foundry.Desktop/Foundry.Desktop.csproj`, and commit it.
2. Tag that commit `v` and the version, such as `v0.2.0`, and push the tag. `publish.yml` tests it, packs it and puts
   it on nuget.org.
3. Change the version in each app.

A version on nuget.org can be hidden but never replaced or deleted, so a mistake needs a new version.

## The artwork

The splash screen's sunrise is worked out, not a picture: `Splash/SunriseScene.cs` is the sunrise on
[whitelightrising.com](https://whitelightrising.com) taken further, with sunlight scattered through a round atmosphere, lit clouds, and a sea that
reflects them. `SunriseView` draws it at up to 30 frames a second on threads of its own, with fewer dots if the PC is
slow (or the build is Debug), and shows only its last moment if Windows' animations are turned off. To see it at
leisure, run the gallery with `slow`.

`Assets/Icons` are the 256 px frames of the apps' own `.ico` files, at 192 px. Replace them when an icon changes.

## Licence

The code is under the [MIT licence](LICENSE). The apps' names and the icons in `src/Foundry.Desktop/Assets/Icons` are
not: see [ASSETS.md](ASSETS.md).
