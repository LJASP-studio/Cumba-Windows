using System.Text.Json;
using Cumba.Core.Agents;
using Cumba.Shell;
using Microsoft.UI.Dispatching;

namespace Cumba.Agents;

/// <summary>
/// Made-up hook events for --fake-agents, so the widget, its cards and the peeks can be seen in
/// a machine without Claude Code or Codex: a Claude session at work, a Codex session that's done,
/// a permission request and a question waiting behind it. No transcript paths, so no transcript
/// is read; the Codex sample only looks its made-up id up in Codex's index, if there is one.
/// </summary>
internal static class AgentSamples
{
    private const string Folder = @"C:\Users\sample\source\notch-app";

    public static void Play(AgentService service, DispatcherQueue queue)
    {
        Send(service, AgentKind.Claude, new { session_id = "sample-claude-work", hook_event_name = "UserPromptSubmit", cwd = Folder, prompt = "Tidy up the settings page and add tests" });
        Send(service, AgentKind.Claude, new
        {
            session_id = "sample-claude-work", hook_event_name = "PreToolUse", cwd = Folder + @"\tests", tool_name = "PowerShell",
            tool_input = new { command = "dotnet test", description = "Run the tests" },
        });
        Send(service, AgentKind.Codex, new { session_id = "sample-codex-done", hook_event_name = "UserPromptSubmit", cwd = Folder, prompt = "Explain the layout code" });
        Send(service, AgentKind.Codex, new
        {
            session_id = "sample-codex-done", hook_event_name = "Stop", cwd = Folder,
            last_assistant_message = "The layout works in **units**: a tab holds up to four, and each widget takes one or two. "
                + "`WidgetCatalog` lists the sizes; the panel lays them out left to right and wraps when a tab is full.",
        });
        Send(service, AgentKind.Claude, new { session_id = "sample-claude-ask", hook_event_name = "UserPromptSubmit", cwd = Folder, prompt = "Pick a color for the new theme" });
        // Other events reach the service through the queue, and a prompt clears its session's
        // requests; so the requests go after them.
        queue.Post("agent samples", () => Requests(service));
    }

    private static void Requests(AgentService service)
    {
        Send(service, AgentKind.Claude, new
        {
            session_id = "sample-claude-work", hook_event_name = "PermissionRequest", cwd = Folder, tool_name = "PowerShell",
            tool_input = new { command = @"Remove-Item -Recurse -Force .\bin, .\obj", description = "Delete the build output" },
        });
        Send(service, AgentKind.Claude, new
        {
            session_id = "sample-claude-ask", hook_event_name = "PermissionRequest", cwd = Folder, tool_name = "AskUserQuestion",
            tool_input = new
            {
                questions = new[]
                {
                    new
                    {
                        question = "Which accent should the new theme use?", header = "Accent", multiSelect = false,
                        options = new[]
                        {
                            new { label = "Teal", description = "Calm, reads well on dark glass" },
                            new { label = "Amber", description = "Warm, close to the default" },
                        },
                    },
                },
            },
        });
    }

    /// <summary>One event as its hook would send it; a request's answer is dropped.</summary>
    private static void Send(AgentService service, AgentKind agent, object payload) =>
        _ = service.ReceiveAsync(agent, JsonSerializer.Serialize(payload), AgentOrigin.None, CancellationToken.None);
}
