using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace WhiteLightRising.Foundry;

/// <param name="About">What an agent can do with the app, in a sentence or two.</param>
/// <param name="Example">Something to ask an agent for, to try it out. It should name the server.</param>
/// <param name="CommandStaysPut">True if the command still works after an update or a move, as a Store app's alias does.</param>
/// <param name="LoadsSavedChanges">True if the app loads a project again when an agent saves the one that is open.</param>
public sealed record ConnectAgentOptions(McpServerEntry Server, string About, string Example, bool CommandStaysPut = false, bool LoadsSavedChanges = false);

/// <summary>
/// Adds the app's MCP server to Claude Code or Claude Desktop, or gives what another agent needs. It
/// does not run a server: an agent starts a copy of its own.
/// </summary>
public sealed class ConnectAgentWindow : Window
{
    private readonly McpServerEntry _server;
    private readonly StackPanel _agents = new();

    /// <summary>The outcome of the last change, shown until the next.</summary>
    private (string Text, bool IsError)? _outcome;

    private ConnectAgentWindow(Window? owner, ConnectAgentOptions options)
    {
        _server = options.Server;
        Title = "Connect an AI agent";
        Parts.SetUp(this, owner, 560);

        StackPanel body = new() { Margin = new Thickness(24, 20, 24, 8) };
        body.Children.Add(Words(options.About, muted: false));
        body.Children.Add(Words("The agent starts its own copy in the background, without a window. " + (options.LoadsSavedChanges
            ? "If it saves the project you have open, the new version is loaded here."
            : "It does not change what you have open here."), top: 6));

        body.Children.Add(Heading("CLAUDE"));
        body.Children.Add(_agents);
        ShowAgents();

        body.Children.Add(Heading("OTHER AGENTS"));
        body.Children.Add(Words("Add this command as a stdio MCP server, or copy it as JSON for an agent with an mcpServers file."));
        body.Children.Add(Box(_server.CommandLine, "Command", new FontFamily("Cascadia Mono, Consolas"), 11));
        body.Children.Add(Row(CopyButton("Copy command", _server.CommandLine), CopyButton("Copy JSON", McpClientConfig.Snippet(_server))));

        body.Children.Add(Heading("THEN TRY ASKING"));
        body.Children.Add(Box(options.Example, "Example request", null, 12));
        body.Children.Add(Row(CopyButton("Copy request", options.Example)));
        if (!options.CommandStaysPut)
        {
            body.Children.Add(Words("Agents start the app from where it is now. If you move it, come back here and press Update.", top: 14));
        }

        Button close = Parts.Button("Close", Close);
        close.IsCancel = true;
        close.HorizontalAlignment = HorizontalAlignment.Right;
        close.Margin = new Thickness(24, 12, 24, 20);

        DockPanel layout = new();
        layout.Children.Add(Parts.Docked(close, Dock.Bottom));
        ScrollViewer scroll = new() { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, TabIndex = 0, Focusable = false };
        KeyboardNavigation.SetTabNavigation(scroll, KeyboardNavigationMode.Local); // Close is docked first, but Tab should reach it last.
        layout.Children.Add(scroll);
        Content = layout;
    }

    public static void Show(Window? owner, ConnectAgentOptions options) => new ConnectAgentWindow(owner, options).ShowDialog();

    /// <summary>A row for each client, from what its settings file now says. Made again after every change.</summary>
    private void ShowAgents()
    {
        _agents.Children.Clear();

        string? cli = AgentIntegration.FindClaudeCli();
        _agents.Children.Add(Agent("Claude Code", AgentIntegration.ClaudeCodeConfigPath,
            cli is null ? "Not found on this computer. Install Claude Code first." : null,
            () => AgentIntegration.AddToClaudeCodeAsync(cli!, _server),
            () => AgentIntegration.RemoveFromClaudeCodeAsync(cli!, _server),
            "It takes effect in new sessions."));

        string desktop = AgentIntegration.ClaudeDesktopConfigPath;
        _agents.Children.Add(Agent("Claude Desktop", desktop,
            AgentIntegration.IsClaudeDesktopInstalled ? null : "Not found on this computer. Install Claude Desktop and open it once first.",
            () => Task.FromResult(McpClientConfig.Register(desktop, _server)),
            () => Task.FromResult(McpClientConfig.Unregister(desktop, _server)),
            "Quit and reopen Claude Desktop for it to take effect."));

        if (_outcome is { } outcome)
        {
            TextBlock text = Words(outcome.Text, top: 4);
            text.SetResourceReference(TextBlock.ForegroundProperty, outcome.IsError ? "DangerBrush" : "SuccessBrush");
            _agents.Children.Add(text);
        }
    }

    /// <param name="unavailable">Why the client cannot be changed from here; null when it can.</param>
    private Border Agent(string name, string configPath, string? unavailable, Func<Task<string?>> add, Func<Task<string?>> remove, string afterwards)
    {
        McpRegistration registration = McpClientConfig.Read(configPath, _server);
        string status = registration.State switch
        {
            McpRegistrationState.Registered => "Connected.",
            McpRegistrationState.Elsewhere => $"Connected to another copy: {registration.Command ?? "unknown"}",
            McpRegistrationState.Unreadable => $"Its settings file could not be read, so it is left alone: {configPath}",
            _ => unavailable ?? "Not connected.",
        };

        StackPanel text = new() { VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(new TextBlock { Text = name, FontWeight = FontWeights.SemiBold });
        text.Children.Add(Words(status, top: 2));

        StackPanel buttons = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        switch (registration.State)
        {
            case McpRegistrationState.NotRegistered:
                AddButton("Add", "Adding…", $"Added to {name}.", add, accent: true);
                break;
            case McpRegistrationState.Elsewhere:
                AddButton("Update", "Updating…", $"{name} now starts this copy.", add, accent: true);
                AddButton("Remove", "Removing…", $"Removed from {name}.", remove);
                break;
            case McpRegistrationState.Registered:
                AddButton("Remove", "Removing…", $"Removed from {name}.", remove);
                break;
        }

        DockPanel row = new();
        row.Children.Add(Parts.Docked(buttons, Dock.Right));
        row.Children.Add(text);
        Border card = new() { Child = row };
        card.SetResourceReference(StyleProperty, "Card");
        return card;

        void AddButton(string label, string working, string done, Func<Task<string?>> change, bool accent = false)
        {
            Button button = null!;
            button = Parts.Button(label, async () =>
            {
                _agents.IsEnabled = false;
                button.Content = working;
                string? error = await change();
                _outcome = error is null ? ($"{done} {afterwards}", false) : (error, true);
                _agents.IsEnabled = true;
                ShowAgents();
                _agents.MoveFocus(new TraversalRequest(FocusNavigationDirection.First)); // The button that had it has gone.
            }, accent);
            button.Margin = new Thickness(8, 0, 0, 0);
            button.IsEnabled = unavailable is null;
            button.ToolTip = unavailable ?? configPath;
            ToolTipService.SetShowOnDisabled(button, true);
            AutomationProperties.SetName(button, $"{label} {name}");
            buttons.Children.Add(button);
        }
    }

    private static TextBlock Heading(string text)
    {
        TextBlock heading = Parts.Section(text);
        heading.Margin = new Thickness(0, 22, 0, 8);
        return heading;
    }

    private static TextBlock Words(string text, bool muted = true, double top = 0)
    {
        TextBlock words = muted ? Parts.Muted(text, 12) : new TextBlock { Text = text, FontSize = 12.5 };
        words.TextWrapping = TextWrapping.Wrap;
        words.Margin = new Thickness(0, top, 0, 0);
        return words;
    }

    private static TextBox Box(string text, string name, FontFamily? font, double size)
    {
        TextBox box = new() { Text = text, IsReadOnly = true, TextWrapping = TextWrapping.Wrap, FontSize = size, Padding = new Thickness(6, 5, 6, 5), Margin = new Thickness(0, 8, 0, 0) };
        if (font is not null) box.FontFamily = font;
        AutomationProperties.SetName(box, name);
        return box;
    }

    private static StackPanel Row(params Button[] buttons)
    {
        StackPanel row = new() { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
        foreach (Button button in buttons) row.Children.Add(button);
        return row;
    }

    private static Button CopyButton(string label, string text)
    {
        Button button = null!;
        button = Parts.Button(label, () =>
        {
            try
            {
                Clipboard.SetText(text);
                button.Content = "Copied";
            }
            catch (COMException)
            {
                // Another program has the clipboard open; the text can still be copied from the box.
                button.Content = "Clipboard busy";
            }
        });
        button.Width = 112;
        button.Margin = new Thickness(0, 0, 8, 0);
        button.MouseLeave += (_, _) => button.Content = label;
        return button;
    }
}
