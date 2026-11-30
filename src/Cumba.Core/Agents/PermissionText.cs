using System.Text.Json;
using Cumba.Core.Localization;

namespace Cumba.Core.Agents;

/// <summary>
/// A permission request in words: a headline for what it asks ("Wants to edit Notch.cs"), the
/// agent's own description of a command, and the request itself in full. The headline and
/// note sit above the full request, never instead of it, since a note can mislead.
/// </summary>
public static class PermissionText
{
    /// <summary>Folder name of the working directory, or "Claude Code" when there's none.</summary>
    public static string ProjectName(this HookPayload payload, Localizer strings) => payload.ProjectFolder ?? strings["Claude Code"];

    public static SafeText Headline(this HookPayload payload, Localizer strings)
    {
        var tool = payload.ToolName ?? "?";
        var path = HookJson.String(payload.ToolInput, "file_path") ?? HookJson.String(payload.ToolInput, "notebook_path");
        var file = path is null ? "" : AgentPaths.LastComponent(path);
        if (AgentStep.ShellTools.Contains(tool))
        {
            return new SafeText(strings["Wants to run a command"]);
        }
        var text = tool switch
        {
            "Edit" or "MultiEdit" or "NotebookEdit" => strings.Format("Wants to edit %@", file),
            "Write" => strings.Format("Wants to write %@", file),
            "Read" => strings.Format("Wants to read %@", file),
            "WebFetch" => strings.Format("Wants to open %@", Host(HookJson.String(payload.ToolInput, "url"))),
            "WebSearch" => strings["Wants to search the web"],
            _ => strings.Format("Wants to use %@", AgentText.ToolName(tool, strings)),
        };
        return new SafeText(text);
    }

    /// <summary>What the agent said the command does (its "description"). It's the agent's claim, so the command itself always shows below it.</summary>
    public static SafeText? Note(this HookPayload payload)
    {
        if (HookJson.String(payload.ToolInput, "description") is not { } description)
        {
            return null;
        }
        var line = AgentText.Collapsed(description);
        return line.Length == 0 ? null : new SafeText(AgentText.Clipped(line, 140));
    }

    /// <summary>
    /// What the request would do, in full and safe to show: the command for a shell, the file
    /// for edits, the address for fetches, otherwise the whole tool input as "name: value" lines.
    /// </summary>
    public static SafeText Detail(this HookPayload payload)
    {
        var input = payload.ToolInput;
        string? known = payload.ToolName switch
        {
            var tool when AgentStep.IsCommandTool(tool) => HookJson.String(input, "command"),
            "Edit" or "Write" or "MultiEdit" or "NotebookEdit" or "Read" =>
                (HookJson.String(input, "file_path") ?? HookJson.String(input, "notebook_path")) is { } path
                    ? HookPayload.ShortPath(path, payload.Cwd)
                    : null,
            "WebFetch" => HookJson.String(input, "url"),
            "WebSearch" => HookJson.String(input, "query"),
            _ => null,
        };
        return new SafeText(known ?? (input is { } fields ? HookJson.FieldLines(fields) : "{}"));
    }

    private static string Host(string? address)
    {
        if (address is null)
        {
            return "";
        }
        return Uri.TryCreate(address, UriKind.Absolute, out var uri) && uri.Host.Length > 0 ? uri.Host : address;
    }
}

/// <summary>Builds the requests the notch shows from hook events; every text shown above Allow is checked the same way.</summary>
public static class AgentRequests
{
    public static PermissionRequest Permission(
        HookPayload payload, AgentSession? session, AgentKind agent, NotchApprovals approvals, Localizer strings, DateTimeOffset now)
    {
        var detail = payload.Detail();
        var project = new SafeText(session?.Place ?? payload.ProjectName(strings));
        var title = new SafeText(session?.DisplayTitle ?? payload.ProjectName(strings));
        var tool = new SafeText(payload.ToolName ?? "?");
        var headline = payload.Headline(strings);
        var note = payload.Note();
        var suspicious = detail.IsSuspicious || project.IsSuspicious || title.IsSuspicious || tool.IsSuspicious
            || headline.IsSuspicious || note?.IsSuspicious == true;
        return new PermissionRequest
        {
            SessionId = payload.SessionId,
            Project = project.Text,
            ToolName = tool.Text,
            Detail = detail.Text,
            IsSuspicious = suspicious,
            CanAllow = !suspicious && approvals.Allows(tool.Text),
            ReceivedAt = now,
            Agent = agent,
            SessionTitle = title.Text,
            Headline = headline.Text,
            Note = note?.Text,
        };
    }

    /// <summary>A question or a plan as a request the notch can answer, or null when it can't be shown.</summary>
    public static PermissionRequest? Question(
        HookPayload payload, AgentSession? session, AgentKind agent, NotchApprovals approvals, Localizer strings, DateTimeOffset now)
    {
        var project = new SafeText(session?.Place ?? payload.ProjectName(strings));
        var title = new SafeText(session?.DisplayTitle ?? payload.ProjectName(strings));
        var suspicious = project.IsSuspicious || title.IsSuspicious;
        RequestKind kind;
        SafeText detail;
        IReadOnlyList<AgentQuestion> questions = [];
        if (payload.ToolName == "AskUserQuestion")
        {
            if (AgentQuestion.Parse(payload.ToolInput) is not { } parsed)
            {
                return null;
            }
            questions = parsed;
            kind = RequestKind.Questions;
            detail = new SafeText(string.Join("\n", parsed.Select(q => q.Question)));
            suspicious |= parsed.Any(q => q.IsSuspicious);
        }
        else
        {
            if (HookJson.String(payload.ToolInput, "plan") is not { Length: > 0 } plan)
            {
                return null;
            }
            kind = RequestKind.Plan;
            detail = new SafeText(plan);
        }
        suspicious |= detail.IsSuspicious;
        var headline = payload.QuestionText(strings["The plan is ready for your review."]) is { } question ? new SafeText(question).Text : "";
        return new PermissionRequest
        {
            SessionId = payload.SessionId,
            Project = project.Text,
            ToolName = payload.ToolName ?? "?",
            Detail = detail.Text,
            IsSuspicious = suspicious,
            CanAllow = !suspicious && (kind != RequestKind.Plan || approvals != NotchApprovals.Never),
            ReceivedAt = now,
            Agent = agent,
            SessionTitle = title.Text,
            Headline = headline,
            Kind = kind,
            Questions = questions,
        };
    }
}
