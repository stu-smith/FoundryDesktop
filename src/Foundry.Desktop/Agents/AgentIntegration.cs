using System.Diagnostics;
using System.IO;
using System.Text;

namespace WhiteLightRising.Foundry;

/// <summary>
/// Adds an app's MCP server to the clients that can start it. Claude
/// Code is changed through its own CLI (<c>claude mcp add</c>), because that is the supported way
/// and Claude Code rewrites its config file all the time; Claude Desktop has no CLI, so its config
/// file is edited directly. Both are read directly to show the current state.
/// </summary>
internal static class AgentIntegration
{
    private static readonly TimeSpan CliTimeout = TimeSpan.FromSeconds(60);

    // ---- Claude Code ----------------------------------------------------------------------------

    /// <summary>Where Claude Code keeps user-scope servers: <c>~/.claude.json</c>, or under CLAUDE_CONFIG_DIR.</summary>
    public static string ClaudeCodeConfigPath =>
        Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR") is { Length: > 0 } directory
            ? Path.Combine(directory, ".claude.json")
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude.json");

    /// <summary>
    /// The <c>claude</c> CLI: on the PATH, or where the native installer and npm put it, since an
    /// app started from the Start menu may not see a PATH change made after sign-in.
    /// </summary>
    public static string? FindClaudeCli()
    {
        string[] names = ["claude.exe", "claude.cmd", "claude.bat"];
        IEnumerable<string> directories = (Environment.GetEnvironmentVariable("PATH") ?? string.Empty)
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Append(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "bin"))
            .Append(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "npm"));

        foreach (string directory in directories)
        {
            foreach (string name in names)
            {
                try
                {
                    string candidate = Path.Combine(directory.Trim('"'), name);
                    if (File.Exists(candidate)) return candidate;
                }
                catch (ArgumentException)
                {
                    // A malformed PATH entry; skip it.
                }
            }
        }

        return null;
    }

    /// <summary>Adds, or re-points, the user-scope entry. Returns null on success, or what went wrong.</summary>
    public static async Task<string?> AddToClaudeCodeAsync(string cli, McpServerEntry server)
    {
        // `mcp add` refuses a name that exists, so an entry for a moved copy goes first.
        foreach (string name in new[] { server.Name, server.FormerName }.OfType<string>())
        {
            if (McpClientConfig.Read(ClaudeCodeConfigPath, name, server.Command).State != McpRegistrationState.NotRegistered)
            {
                await RunAsync(cli, "mcp", "remove", name, "--scope", "user");
            }
        }

        (int exitCode, string output) = await RunAsync(cli, ["mcp", "add", "--scope", "user", server.Name, "--", server.Command, .. server.Arguments]);
        return exitCode == 0 ? null : Failure("claude mcp add", exitCode, output);
    }

    public static async Task<string?> RemoveFromClaudeCodeAsync(string cli, McpServerEntry server)
    {
        (int exitCode, string output) = await RunAsync(cli, "mcp", "remove", server.Name, "--scope", "user");
        return exitCode == 0 || McpClientConfig.Read(ClaudeCodeConfigPath, server).State == McpRegistrationState.NotRegistered
            ? null
            : Failure("claude mcp remove", exitCode, output);
    }

    // ---- Claude Desktop -------------------------------------------------------------------------

    /// <summary>
    /// Claude Desktop's config file. The Microsoft Store build keeps its app data in a virtualised
    /// folder under its package, so that one is used when it exists.
    /// </summary>
    public static string ClaudeDesktopConfigPath => ClaudeDesktopFolder is { } folder
        ? Path.Combine(folder, "claude_desktop_config.json")
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Claude", "claude_desktop_config.json");

    /// <summary>True once Claude Desktop has run on this account and made its settings folder.</summary>
    public static bool IsClaudeDesktopInstalled => ClaudeDesktopFolder is not null;

    private static string? ClaudeDesktopFolder
    {
        get
        {
            try
            {
                string packages = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Packages");
                if (Directory.Exists(packages))
                {
                    foreach (string package in Directory.EnumerateDirectories(packages, "Claude_*"))
                    {
                        string folder = Path.Combine(package, "LocalCache", "Roaming", "Claude");
                        if (Directory.Exists(folder)) return folder;
                    }
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // Fall back to the ordinary location.
            }

            string roaming = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Claude");
            return Directory.Exists(roaming) ? roaming : null;
        }
    }

    // ---- helpers ----------------------------------------------------------------------------------

    /// <summary>Runs the CLI without a console window. A .cmd shim (an npm install) has to go through cmd.exe.</summary>
    internal static async Task<(int ExitCode, string Output)> RunAsync(string cli, params string[] arguments)
    {
        ProcessStartInfo start = new()
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };

        if (cli.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            start.FileName = cli;
            foreach (string argument in arguments) start.ArgumentList.Add(argument);
        }
        else
        {
            // /s takes everything between the outer quotes as the command line, quoting intact.
            start.FileName = Environment.GetEnvironmentVariable("ComSpec") ?? "cmd.exe";
            start.Arguments = $"/d /s /c \"{string.Join(' ', arguments.Prepend(cli).Select(Quote))}\"";
        }

        try
        {
            using Process process = Process.Start(start) ?? throw new InvalidOperationException($"{cli} did not start.");
            Task<string> output = process.StandardOutput.ReadToEndAsync();
            Task<string> error = process.StandardError.ReadToEndAsync();

            using CancellationTokenSource timeout = new(CliTimeout);
            try
            {
                await process.WaitForExitAsync(timeout.Token);
            }
            catch (OperationCanceledException)
            {
                process.Kill(entireProcessTree: true);
                return (-1, $"{Path.GetFileName(cli)} did not finish within {CliTimeout.TotalSeconds:0} seconds.");
            }

            return (process.ExitCode, ((await output) + "\n" + (await error)).Trim());
        }
        catch (Exception exception) when (exception is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
        {
            return (-1, exception.Message);
        }
    }

    private static string Quote(string argument) =>
        argument.Length > 0 && !argument.Any(c => char.IsWhiteSpace(c) || c is '&' or '|' or '<' or '>' or '^' or '(' or ')')
            ? argument
            : $"\"{argument}\"";

    private static string Failure(string command, int exitCode, string output) =>
        output.Length > 0 ? $"{command} failed: {output}" : $"{command} failed (exit code {exitCode}).";
}
