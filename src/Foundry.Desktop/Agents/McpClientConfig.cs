using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace WhiteLightRising.Foundry;

/// <summary>An app's MCP server, as an agent starts it.</summary>
/// <param name="Name">What it is registered as in every client, such as "music-foundry".</param>
/// <param name="Command">The full path of the program to start.</param>
/// <param name="Arguments">Such as <c>--mcp</c>, for an app that is its own server.</param>
/// <param name="FormerName">A name the server used to have. Adding the server removes that entry.</param>
public sealed record McpServerEntry(string Name, string Command, IReadOnlyList<string> Arguments, string? FormerName = null)
{
    /// <summary>The command line, for a client this library does not know how to configure.</summary>
    public string CommandLine => string.Join(' ', Arguments.Prepend($"\"{Command}\""));
}

/// <summary>Whether an MCP client's config starts this app, as read from the client's config file.</summary>
public enum McpRegistrationState
{
    /// <summary>No entry for the server — or no config file at all yet.</summary>
    NotRegistered,

    /// <summary>An entry that starts this copy of the app.</summary>
    Registered,

    /// <summary>An entry that starts some other path: an old or moved copy of the app.</summary>
    Elsewhere,

    /// <summary>The file exists but is not JSON this can read; it is never written over.</summary>
    Unreadable,
}

/// <param name="State">What the config says.</param>
/// <param name="Command">The command the entry runs, when there is one.</param>
public sealed record McpRegistration(McpRegistrationState State, string? Command = null);

/// <summary>
/// Reads and edits the <c>mcpServers</c> section that MCP clients keep in a JSON config file —
/// Claude Desktop's <c>claude_desktop_config.json</c>, and the user scope of Claude Code's
/// <c>~/.claude.json</c>, share the shape <c>{"mcpServers":{"name":{"command":…,"args":[…]}}}</c>.
/// Everything else in the file is kept as it was, and a file that cannot be read is left alone
/// rather than replaced.
/// </summary>
public static class McpClientConfig
{
    private static readonly JsonSerializerOptions _indented = new() { WriteIndented = true };

    public static McpRegistration Read(string configPath, McpServerEntry server) => Read(configPath, server.Name, server.Command);

    internal static McpRegistration Read(string configPath, string name, string command)
    {
        if (!File.Exists(configPath)) return new(McpRegistrationState.NotRegistered);

        JsonObject? root;
        try
        {
            root = JsonNode.Parse(File.ReadAllText(configPath), documentOptions: new JsonDocumentOptions
            {
                AllowTrailingCommas = true,
                CommentHandling = JsonCommentHandling.Skip,
            }) as JsonObject;
        }
        catch (Exception exception) when (exception is JsonException or IOException or UnauthorizedAccessException)
        {
            return new(McpRegistrationState.Unreadable);
        }

        if (root is null) return new(McpRegistrationState.Unreadable);
        if (root["mcpServers"] is not JsonObject servers || servers[name] is not JsonObject entry)
        {
            return new(McpRegistrationState.NotRegistered);
        }

        string? registered = entry["command"] is JsonValue value && value.TryGetValue(out string? text) ? text : null;
        return registered is not null && SamePath(registered, command)
            ? new(McpRegistrationState.Registered, registered)
            : new(McpRegistrationState.Elsewhere, registered);
    }

    /// <summary>
    /// Adds or replaces the server's entry, creating the file if need be. Returns null on success,
    /// or why the file was not changed.
    /// </summary>
    public static string? Register(string configPath, McpServerEntry server) =>
        Edit(configPath, servers =>
        {
            if (server.FormerName is { } former) servers.Remove(former);
            servers[server.Name] = Entry(server);
        });

    /// <summary>Removes the server's entry, if there is one. Returns null on success, or why the file was not changed.</summary>
    public static string? Unregister(string configPath, McpServerEntry server) =>
        File.Exists(configPath) ? Edit(configPath, servers => servers.Remove(server.Name)) : null;

    /// <summary>The server's entry as a client config snippet, for agents this app does not know about.</summary>
    public static string Snippet(McpServerEntry server) =>
        new JsonObject { ["mcpServers"] = new JsonObject { [server.Name] = Entry(server) } }.ToJsonString(_indented);

    private static JsonObject Entry(McpServerEntry server) => new()
    {
        ["command"] = server.Command,
        ["args"] = new JsonArray(server.Arguments.Select(a => (JsonNode?)JsonValue.Create(a)).ToArray()),
    };

    private static string? Edit(string configPath, Action<JsonObject> change)
    {
        try
        {
            JsonObject root;
            if (File.Exists(configPath))
            {
                string text = File.ReadAllText(configPath);
                if (string.IsNullOrWhiteSpace(text))
                {
                    root = [];
                }
                else if (JsonNode.Parse(text, documentOptions: new JsonDocumentOptions { AllowTrailingCommas = true }) is JsonObject parsed)
                {
                    root = parsed;
                }
                else
                {
                    return $"{configPath} does not hold a JSON object, so it was left alone.";
                }
            }
            else
            {
                root = [];
            }

            if (root["mcpServers"] is not JsonObject servers)
            {
                if (root["mcpServers"] is not null) return $"'mcpServers' in {configPath} is not an object, so the file was left alone.";
                servers = [];
                root["mcpServers"] = servers;
            }

            change(servers);

            if (Path.GetDirectoryName(configPath) is { Length: > 0 } directory) Directory.CreateDirectory(directory);

            // Through a temporary file, like a project save, so a failed write cannot cost the client its config.
            string temporary = configPath + ".tmp";
            File.WriteAllText(temporary, root.ToJsonString(_indented));
            File.Move(temporary, configPath, overwrite: true);
            return null;
        }
        catch (JsonException exception)
        {
            return $"{configPath} is not valid JSON ({exception.Message}), so it was left alone.";
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return $"{configPath} could not be written: {exception.Message}";
        }
    }

    private static bool SamePath(string a, string b)
    {
        try
        {
            a = Path.GetFullPath(a);
            b = Path.GetFullPath(b);
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            // Compare as written.
        }

        return string.Equals(a, b, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
    }
}
