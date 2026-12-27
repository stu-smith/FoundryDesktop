using System.IO;
using System.Text.Json;
using WhiteLightRising.Foundry;

namespace Foundry.Desktop.Tests;

public sealed class AgentTests : IDisposable
{
    private static readonly McpServerEntry _server = new("music-foundry", @"C:\New Place\MusicFoundry.exe", ["--mcp"], FormerName: "tunes");
    private readonly string _folder = Directory.CreateTempSubdirectory("foundry agents ").FullName;

    private string ConfigPath => Path.Combine(_folder, "sub", "config.json");

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void A_server_is_added_to_a_new_file_and_removed()
    {
        Assert.Equal(McpRegistrationState.NotRegistered, McpClientConfig.Read(ConfigPath, _server).State);
        Assert.Null(McpClientConfig.Register(ConfigPath, _server));
        Assert.Equal(McpRegistrationState.Registered, McpClientConfig.Read(ConfigPath, _server).State);
        Assert.Null(McpClientConfig.Unregister(ConfigPath, _server));
        Assert.Equal(McpRegistrationState.NotRegistered, McpClientConfig.Read(ConfigPath, _server).State);
    }

    [Fact]
    public void Updating_keeps_everything_else_in_the_file()
    {
        Write("""
            {"theme":"dark","mcpServers":{"other":{"command":"x.exe","args":["a"]},"tunes":{"command":"old.exe"},
             "music-foundry":{"command":"C:/old/MusicFoundry.exe","args":["--mcp"]}},"extra":[1,2]}
            """);
        Assert.Equal(new McpRegistration(McpRegistrationState.Elsewhere, "C:/old/MusicFoundry.exe"), McpClientConfig.Read(ConfigPath, _server));

        Assert.Null(McpClientConfig.Register(ConfigPath, _server));
        JsonElement root = JsonDocument.Parse(File.ReadAllText(ConfigPath)).RootElement;
        Assert.Equal("dark", root.GetProperty("theme").GetString());
        Assert.Equal(2, root.GetProperty("extra").GetArrayLength());
        JsonElement servers = root.GetProperty("mcpServers");
        Assert.Equal(["other", "music-foundry"], servers.EnumerateObject().Select(p => p.Name));
        Assert.Equal("x.exe", servers.GetProperty("other").GetProperty("command").GetString());
        Assert.Equal(_server.Command, servers.GetProperty("music-foundry").GetProperty("command").GetString());
        Assert.Equal("--mcp", servers.GetProperty("music-foundry").GetProperty("args")[0].GetString());
    }

    [Theory]
    [InlineData("{\"mcpServers\": {oops", McpRegistrationState.Unreadable)]
    [InlineData("[1]", McpRegistrationState.Unreadable)]
    [InlineData("{\"mcpServers\":[]}", McpRegistrationState.NotRegistered)]
    public void A_file_it_does_not_understand_is_left_alone(string content, McpRegistrationState state)
    {
        Write(content);
        Assert.Equal(state, McpClientConfig.Read(ConfigPath, _server).State);
        Assert.NotNull(McpClientConfig.Register(ConfigPath, _server));
        Assert.Equal(content, File.ReadAllText(ConfigPath));
    }

    [Fact]
    public void The_command_line_and_snippet_can_be_pasted()
    {
        Assert.Equal("\"C:\\New Place\\MusicFoundry.exe\" --mcp", _server.CommandLine);
        Write(McpClientConfig.Snippet(_server));
        Assert.Equal(McpRegistrationState.Registered, McpClientConfig.Read(ConfigPath, _server).State);
    }

    [Fact]
    public async Task The_cli_gets_its_arguments_whole_through_a_cmd_shim()
    {
        string shim = Path.Combine(_folder, "claude.cmd");
        File.WriteAllText(shim, "@echo off\r\nfor %%a in (%*) do echo [%%~a]\r\nexit /b 3\r\n");
        (int exitCode, string output) = await AgentIntegration.RunAsync(shim, "mcp", "add", "--", _server.Command, "--mcp");
        Assert.Equal(3, exitCode);
        Assert.Equal(["[mcp]", "[add]", "[--]", $"[{_server.Command}]", "[--mcp]"], output.ReplaceLineEndings("\n").Split('\n'));
    }

    private void Write(string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(ConfigPath)!);
        File.WriteAllText(ConfigPath, content);
    }
}
