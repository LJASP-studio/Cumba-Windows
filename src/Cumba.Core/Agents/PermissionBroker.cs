using System.Text.Json;
using Cumba.Core.Notch;

namespace Cumba.Core.Agents;

/// <summary>What a request waiting in the notch is: a permission, a question (AskUserQuestion) or a plan (ExitPlanMode).</summary>
public enum RequestKind
{
    Permission,
    /// <summary>Answered with the chosen options.</summary>
    Questions,
    /// <summary>Allow approves the plan, Deny sends it back for more planning.</summary>
    Plan,
}

/// <summary>A request the notch shows until the user answers it. Every shown text is escaped (<see cref="SafeText"/>).</summary>
public sealed record PermissionRequest
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required string SessionId { get; init; }
    /// <summary>"project › subfolder", escaped.</summary>
    public required string Project { get; init; }
    public required string ToolName { get; init; }
    /// <summary>Everything the request would do, escaped.</summary>
    public required string Detail { get; init; }
    /// <summary>Hidden characters or truncation found; Allow isn't offered then.</summary>
    public bool IsSuspicious { get; init; }
    /// <summary>False when the request is suspicious or Settings turn off Allow for this tool.</summary>
    public bool CanAllow { get; init; }
    public DateTimeOffset ReceivedAt { get; init; }
    public AgentKind Agent { get; init; } = AgentKind.Claude;
    /// <summary>The session's title, or its project when it has none.</summary>
    public string SessionTitle { get; init; } = "";
    /// <summary>What it asks for in a few words, e.g. "Wants to run a command".</summary>
    public string Headline { get; init; } = "";
    /// <summary>The agent's own words on what the command does, when it gave them.</summary>
    public string? Note { get; init; }
    public RequestKind Kind { get; init; } = RequestKind.Permission;
    /// <summary>The questions of a <see cref="RequestKind.Questions"/> request.</summary>
    public IReadOnlyList<AgentQuestion> Questions { get; init; } = [];
}

public enum DecisionKind
{
    Allow,
    Deny,
    /// <summary>An empty answer: the agent goes on with its own permission dialog.</summary>
    AskInTerminal,
    /// <summary>AskUserQuestion's answers: question text → chosen label(s).</summary>
    Answers,
}

/// <summary>The user's answer to a request.</summary>
public sealed record AgentDecision(DecisionKind Kind, IReadOnlyDictionary<string, string>? Answers = null)
{
    public static readonly AgentDecision Allow = new(DecisionKind.Allow);
    public static readonly AgentDecision Deny = new(DecisionKind.Deny);
    public static readonly AgentDecision AskInTerminal = new(DecisionKind.AskInTerminal);

    public static AgentDecision WithAnswers(IReadOnlyDictionary<string, string> answers) => new(DecisionKind.Answers, answers);
}

/// <summary>
/// Holds permission requests until the user answers in the notch. Each request keeps its hook
/// waiting; it is answered with the user's decision, or with "ask in the terminal" before the
/// hook times out. Used on one thread (the UI's); answers continue asynchronously.
/// </summary>
public sealed class PermissionBroker(Func<IOneShotTimer> timers, TimeSpan? timeout = null)
{
    /// <summary>The hook waits 300 s; answer 10 s earlier so the agent gets an answer.</summary>
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(290);

    private readonly TimeSpan timeout = timeout ?? DefaultTimeout;
    private readonly List<PermissionRequest> pending = [];
    private readonly Dictionary<Guid, (TaskCompletionSource<AgentDecision> Answer, IOneShotTimer Timer)> waiting = [];

    /// <summary>Oldest first; the notch shows the first one and the count.</summary>
    public IReadOnlyList<PermissionRequest> Pending => pending;

    /// <summary>Raised whenever a request arrives or is answered, also by timeout.</summary>
    public event Action? PendingChanged;

    /// <summary>Waits for the user's decision; "ask in the terminal" when the time runs out.</summary>
    public Task<AgentDecision> Decide(PermissionRequest request)
    {
        var answer = new TaskCompletionSource<AgentDecision>(TaskCreationOptions.RunContinuationsAsynchronously);
        var timer = timers();
        pending.Add(request);
        waiting[request.Id] = (answer, timer);
        timer.Start(timeout, () => Resolve(request.Id, AgentDecision.AskInTerminal));
        PendingChanged?.Invoke();
        return answer.Task;
    }

    public void Resolve(Guid id, AgentDecision decision)
    {
        var index = pending.FindIndex(r => r.Id == id);
        if (index < 0 || !waiting.Remove(id, out var entry))
        {
            return;
        }
        var request = pending[index];
        // Allow and answers reach the agent only for a request that offered them.
        var final = decision.Kind switch
        {
            DecisionKind.Allow when !request.CanAllow => AgentDecision.AskInTerminal,
            DecisionKind.Answers => request.CanAllow && AnswersFit(decision.Answers, request) ? decision : AgentDecision.AskInTerminal,
            _ => decision,
        };
        pending.RemoveAt(index);
        entry.Timer.Cancel();
        entry.Answer.TrySetResult(final);
        PendingChanged?.Invoke();
    }

    /// <summary>A later event of the same session means its open requests were answered elsewhere.</summary>
    public void ResolveAll(string sessionId)
    {
        foreach (var request in pending.Where(r => r.SessionId == sessionId).ToList())
        {
            Resolve(request.Id, AgentDecision.AskInTerminal);
        }
    }

    /// <summary>The session moved past a question or a plan: it was answered in the agent.</summary>
    public void ResolveQuestions(string sessionId, string? toolName)
    {
        foreach (var request in pending.Where(r => r.SessionId == sessionId && r.Kind != RequestKind.Permission && r.ToolName == toolName).ToList())
        {
            Resolve(request.Id, AgentDecision.AskInTerminal);
        }
    }

    public bool HasPending(string sessionId) => pending.Any(r => r.SessionId == sessionId);

    /// <summary>One answer per question, each made of that question's own labels.</summary>
    private static bool AnswersFit(IReadOnlyDictionary<string, string>? answers, PermissionRequest request)
    {
        if (request.Kind != RequestKind.Questions || answers is null || answers.Count != request.Questions.Count)
        {
            return false;
        }
        return request.Questions.All(question =>
        {
            if (!answers.TryGetValue(question.Question, out var answer))
            {
                return false;
            }
            var labels = question.Options.Select(o => o.Label).ToHashSet(StringComparer.Ordinal);
            return labels.Contains(answer) || (question.MultiSelect && answer.Split(", ").All(labels.Contains));
        });
    }

    /// <summary>
    /// What the hook prints for a decision, as the Mac answers: empty for "ask in the terminal".
    /// The question tools need their input back with an allow: the plan as it was, or the
    /// questions plus the answers. Keys are sorted at every level.
    /// </summary>
    public static string ResponseBody(AgentDecision decision, string? toolName = null, JsonElement? input = null)
    {
        var isQuestionTool = toolName is not null && HookPayload.QuestionTools.Contains(toolName);
        if (decision.Kind == DecisionKind.AskInTerminal
            || (decision.Kind == DecisionKind.Answers && toolName != "AskUserQuestion"))
        {
            return "";
        }
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WritePropertyName("hookSpecificOutput");
            writer.WriteStartObject();
            writer.WritePropertyName("decision");
            writer.WriteStartObject();
            switch (decision.Kind)
            {
                case DecisionKind.Allow:
                    writer.WriteString("behavior", "allow");
                    if (isQuestionTool)
                    {
                        writer.WritePropertyName("updatedInput");
                        WriteInput(writer, input, null);
                    }
                    break;
                case DecisionKind.Answers:
                    writer.WriteString("behavior", "allow");
                    writer.WritePropertyName("updatedInput");
                    WriteInput(writer, input, decision.Answers);
                    break;
                default:
                    writer.WriteString("behavior", "deny");
                    writer.WriteString("message", toolName == "ExitPlanMode"
                        ? "The user wants changes to the plan. Keep planning and ask again."
                        : "Denied in Cumba.");
                    break;
            }
            writer.WriteEndObject();
            writer.WriteString("hookEventName", "PermissionRequest");
            writer.WriteEndObject();
            writer.WriteEndObject();
        }
        return System.Text.Encoding.UTF8.GetString(stream.ToArray());
    }

    /// <summary>The tool's input with sorted keys; with answers, their "answers" field replaces any it had.</summary>
    private static void WriteInput(Utf8JsonWriter writer, JsonElement? input, IReadOnlyDictionary<string, string>? answers)
    {
        var fields = input is { ValueKind: JsonValueKind.Object } o ? HookJson.Fields(o) : new List<KeyValuePair<string, JsonElement>>();
        writer.WriteStartObject();
        var wroteAnswers = false;
        foreach (var (key, value) in fields)
        {
            if (answers is not null && !wroteAnswers && string.CompareOrdinal(key, "answers") >= 0)
            {
                WriteAnswers(writer, answers);
                wroteAnswers = true;
                if (key == "answers")
                {
                    continue;
                }
            }
            writer.WritePropertyName(key);
            HookJson.WriteSorted(writer, value);
        }
        if (answers is not null && !wroteAnswers)
        {
            WriteAnswers(writer, answers);
        }
        writer.WriteEndObject();
    }

    private static void WriteAnswers(Utf8JsonWriter writer, IReadOnlyDictionary<string, string> answers)
    {
        writer.WritePropertyName("answers");
        writer.WriteStartObject();
        foreach (var (question, label) in answers.OrderBy(a => a.Key, StringComparer.Ordinal))
        {
            writer.WriteString(question, label);
        }
        writer.WriteEndObject();
    }
}
