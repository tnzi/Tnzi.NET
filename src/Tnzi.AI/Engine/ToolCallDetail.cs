namespace Tnzi.AI.Engine;

/// <summary>
/// Tool call execution detail (name + duration, for client-side benchmarking)
/// </summary>
/// <remarks>
/// <para>
/// The built-in engine reports a call once it has run: name, duration and outcome.
/// </para>
/// <para>
/// A run on an external CLI runtime reports each call twice under the same <see cref="Id"/>: when the agent makes it
/// (<see cref="Status"/> <c>running</c>, with <see cref="Input"/>) and when its result arrives (<c>completed</c> or
/// <c>failed</c>, with <see cref="Result"/>). Clients merge the updates by id. The reply stored on the thread carries
/// one merged entry per call, so a reloaded conversation shows the same cards the stream showed.
/// </para>
/// <para>
/// The fields added for that are left out of the JSON when they are null, so the entries the built-in engine stores
/// keep their shape.
/// </para>
/// </remarks>
public class ToolCallDetail
{
    /// <summary>Tool name</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Execution duration in milliseconds</summary>
    public double DurationMs { get; set; }

    /// <summary>Whether the tool call succeeded</summary>
    public bool IsSuccess { get; set; } = true;

    /// <summary>Error message (only when IsSuccess is false)</summary>
    public string? Error { get; set; }

    /// <summary>Tool call id: pairs the updates of one call.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Id { get; set; }

    /// <summary>The arguments the agent called the tool with, as the JSON object it sent.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public JsonElement? Input { get; set; }

    /// <summary>Call status: <c>running</c>, <c>completed</c> or <c>failed</c> (see <see cref="ToolCallStatuses"/>).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Status { get; set; }

    /// <summary>
    /// What the tool returned: text and image blocks, in order. Text is capped per call and images are stored
    /// as attachments and referenced by id (limits in the AI.Cli module documentation).
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<ToolResultBlockDto>? Result { get; set; }

    /// <summary>
    /// How many characters of the reply text had been written when the call was made. Lets a client place the
    /// call card between the paragraphs it came between, live and after a reload alike.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? TextOffset { get; set; }

    /// <summary>
    /// The <see cref="Id"/> of the sub-agent dispatch this call was made in (a call the sub-agent made, not the main
    /// agent). Null for the main agent's own calls. A client lists such calls under the dispatch's card, not in the reply.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ParentId { get; set; }

    /// <summary>
    /// Set when this call started a CLI task: a sub-agent (claude's <c>Agent</c> tool) or a command running in the
    /// background. What it is, how far it got and, for a sub-agent, what it did. The call itself completes when it
    /// returns, which for a background task is at once; <see cref="ToolTaskDetail.Status"/> is the task's own state.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ToolTaskDetail? Task { get; set; }

    /// <summary>
    /// Set when the call waited on the user: a permission it asked for, a question it asked or a plan it handed in, and
    /// how that was resolved. A client shows it as a receipt that stays in the conversation after the card is gone.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ToolInteractionDetail? Interaction { get; set; }

    /// <summary>
    /// The files the call changed, as the CLI reported them (claude's <c>structuredPatch</c> with real line numbers, an ACP
    /// <c>diff</c> content block as old and new text). Null when the CLI reported none; a client then works the change out
    /// from <see cref="Input"/> (an <c>apply_patch</c> text, or <c>Edit</c> / <c>MultiEdit</c> / <c>Write</c> arguments).
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<ToolFileChange>? FileChanges { get; set; }

    /// <summary>A copy that shares nothing mutable with this instance.</summary>
    public ToolCallDetail Copy()
    {
        var copy = (ToolCallDetail)MemberwiseClone();
        copy.Result = Result?.ToList();
        copy.FileChanges = FileChanges?.ToList();
        copy.Task = Task?.Copy();
        copy.Interaction = Interaction?.Copy();
        return copy;
    }
}

/// <summary>
/// What a tool call waited on the user for, and how it was resolved (<see cref="ToolCallDetail.Interaction"/>).
/// </summary>
/// <remarks>
/// Filled from the run's request and outcome events, so the reply stored on the thread carries it and a reloaded
/// conversation shows the same receipt the stream showed. The fields of an outcome are null while it waits.
/// </remarks>
public class ToolInteractionDetail
{
    /// <summary>The request's id (what the answer endpoint takes).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Guid? RequestId { get; set; }

    /// <summary><c>permission</c>, <c>question</c> or <c>plan</c> (the request's kind).</summary>
    public string Kind { get; set; } = "permission";

    /// <summary><c>Pending</c>, <c>Allowed</c>, <c>Denied</c>, <c>TimedOut</c> or <c>Cancelled</c>.</summary>
    public string Status { get; set; } = "Pending";

    /// <summary>The title the CLI gave the request.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Title { get; set; }

    /// <summary>A question request's questions, in the order asked.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<ToolInteractionQuestion>? Questions { get; set; }

    /// <summary>A plan request's plan (markdown).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Plan { get; set; }

    /// <summary>The option chosen (its id).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? OptionId { get; set; }

    /// <summary>The option chosen, as the request named it (e.g. <c>Allow once</c>).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? OptionLabel { get; set; }

    /// <summary>A question's answers: question text → the answers given.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Dictionary<string, List<string>>? Answers { get; set; }

    /// <summary>What the user told the agent with a refusal.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Feedback { get; set; }

    /// <summary>The device or client the answer came from, as the answer named it (e.g. <c>phone</c>).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ResolvedOn { get; set; }

    /// <summary>When it was resolved (UTC).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateTime? ResolvedAt { get; set; }

    /// <summary>A copy that shares nothing mutable with this instance.</summary>
    public ToolInteractionDetail Copy()
    {
        var copy = (ToolInteractionDetail)MemberwiseClone();
        copy.Questions = Questions?.ToList();
        copy.Answers = Answers?.ToDictionary(a => a.Key, a => a.Value.ToList(), StringComparer.Ordinal);
        return copy;
    }
}

/// <summary>One question of a question request (<see cref="ToolInteractionDetail.Questions"/>).</summary>
public class ToolInteractionQuestion
{
    /// <summary>The question.</summary>
    public string Question { get; set; } = string.Empty;

    /// <summary>Its short header, when the agent gave one.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Header { get; set; }

    /// <summary>Whether more than one answer could be chosen.</summary>
    public bool MultiSelect { get; set; }
}

/// <summary>
/// A task an external CLI agent started (<see cref="ToolCallDetail.Task"/>): a sub-agent, or a command running in the background.
/// </summary>
/// <remarks>
/// A sub-agent's tool calls are entries of the same reply's tool-call list with <see cref="ToolCallDetail.ParentId"/> set to the
/// dispatch's id; <see cref="Steps"/> gives the order of those calls and of the text the sub-agent wrote. A sub-agent
/// the sub-agent dispatched in turn is one of those calls, with a <see cref="ToolCallDetail.Task"/> of its own.
/// </remarks>
public class ToolTaskDetail
{
    /// <summary>The CLI's task id: what stopping the task takes.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? TaskId { get; set; }

    /// <summary><c>agent</c> (a sub-agent), <c>command</c> (a command in the background), or the CLI's own word for another kind.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Kind { get; set; }

    /// <summary>The model a sub-agent answers with, when its replies were seen (a nested sub-agent's are not streamed).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Model { get; set; }

    /// <summary>The sub-agent's type (claude's <c>subagent_type</c>, e.g. <c>general-purpose</c>).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? AgentType { get; set; }

    /// <summary>The short description it was dispatched with.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Description { get; set; }

    /// <summary>The task it was given.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Prompt { get; set; }

    /// <summary>
    /// Whether it runs in the background (the dispatch returned at once; the CLI is told when it finishes). Null when not
    /// known: a stand-in for a task started by an earlier run sees only its progress and outcome, which do not say.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? Background { get; set; }

    /// <summary><c>running</c>, <c>completed</c>, <c>failed</c> or <c>stopped</c>.</summary>
    public string Status { get; set; } = "running";

    /// <summary>
    /// When it started (UTC), for a client to show how long it has been running: when the call that started it began, or
    /// when the CLI reported the task starting. Null when neither was seen (a stand-in for a task of an earlier run).
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateTime? StartedAt { get; set; }

    /// <summary>How long it ran, in milliseconds, as the CLI last reported.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? DurationMs { get; set; }

    /// <summary>How many tool calls it made, as the CLI last reported (it also counts calls of sub-agents it dispatched, whose own calls are not streamed).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? ToolUseCount { get; set; }

    /// <summary>Tokens it used, as the CLI last reported.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? TotalTokens { get; set; }

    /// <summary>What it is doing now (e.g. "Reading alpha.txt").</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Activity { get; set; }

    /// <summary>The report it handed back when it finished.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Result { get; set; }

    /// <summary>What it did, in order: the text it wrote and its tool calls (by id).</summary>
    public List<ToolTaskStep> Steps { get; set; } = [];

    /// <summary>A copy that shares nothing mutable with this instance.</summary>
    public ToolTaskDetail Copy()
    {
        var copy = (ToolTaskDetail)MemberwiseClone();
        copy.Steps = Steps.Select(s => new ToolTaskStep { Type = s.Type, Text = s.Text, ToolCallId = s.ToolCallId }).ToList();
        return copy;
    }
}

/// <summary>
/// One step of a sub-agent (<see cref="ToolTaskDetail.Steps"/>).
/// </summary>
public class ToolTaskStep
{
    /// <summary>Text step.</summary>
    public const string TextType = "text";

    /// <summary>Tool-call step.</summary>
    public const string ToolType = "tool";

    /// <summary><c>text</c> or <c>tool</c>.</summary>
    public string Type { get; set; } = TextType;

    /// <summary>The text the sub-agent wrote (a text step).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Text { get; set; }

    /// <summary>The <see cref="ToolCallDetail.Id"/> of the call (a tool step).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ToolCallId { get; set; }
}

/// <summary>
/// One block of a tool result.
/// </summary>
public class ToolResultBlockDto
{
    /// <summary>Block type: <c>text</c>, <c>image</c> or <c>file</c> (a file the tool handed over, by name and URI).</summary>
    public string Type { get; set; } = string.Empty;

    /// <summary>Text of a text block.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Text { get; set; }

    /// <summary>Media type of an image block, e.g. <c>image/png</c>.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? MediaType { get; set; }

    /// <summary>
    /// The stored image, readable by the thread's owner at <c>GET threads/{threadId}/attachments/{attachmentId}</c>.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Guid? AttachmentId { get; set; }

    /// <summary>Name of a file block, e.g. <c>report.pdf</c>.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Name { get; set; }

    /// <summary>
    /// URI of a file block, as the tool gave it. What it links to in a chat UI is the consumer's call (its own storage URL scheme).
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Uri { get; set; }
}

/// <summary>
/// One file a tool call changed (<see cref="ToolCallDetail.FileChanges"/>).
/// </summary>
/// <remarks>
/// Either <see cref="Hunks"/> (line ranges with their lines, each prefixed <c>' '</c>, <c>'+'</c> or <c>'-'</c>) or
/// <see cref="OldText"/> / <see cref="NewText"/> (the whole before and after of the edited region; a client diffs them).
/// What is stored is capped (<see cref="MaxLines"/> lines, <see cref="MaxChars"/> characters per call); <see cref="Truncated"/>
/// says something was left out.
/// </remarks>
public sealed class ToolFileChange
{
    /// <summary>Most lines kept per call, over all its files.</summary>
    public const int MaxLines = 2000;

    /// <summary>Most characters kept per call, over all its files.</summary>
    public const int MaxChars = 96_000;

    /// <summary>The file's path as the agent named it.</summary>
    public string Path { get; set; } = string.Empty;

    /// <summary>The path it had before, when the call moved it.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? OldPath { get; set; }

    /// <summary><c>create</c>, <c>update</c> or <c>delete</c>; null when the CLI did not say.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Kind { get; set; }

    /// <summary>The changed line ranges, in file order.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<ToolFileHunk>? Hunks { get; set; }

    /// <summary>The text before the change (when the CLI gave whole texts rather than hunks).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? OldText { get; set; }

    /// <summary>The text after the change (when the CLI gave whole texts rather than hunks).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? NewText { get; set; }

    /// <summary>Part of the change was left out to stay within the caps.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Truncated { get; set; }

    /// <summary>
    /// The changes cut to the caps: hunks and lines are kept in order until <see cref="MaxLines"/> lines or
    /// <see cref="MaxChars"/> characters are used, and every file that lost something is marked <see cref="Truncated"/>.
    /// </summary>
    public static List<ToolFileChange> Cap(IEnumerable<ToolFileChange> changes)
    {
        var lines = 0;
        var chars = 0;
        var capped = new List<ToolFileChange>();
        foreach (var change in changes)
        {
            var copy = new ToolFileChange
            {
                Path = change.Path, OldPath = change.OldPath, Kind = change.Kind, Truncated = change.Truncated
            };
            if (change.Hunks is { } hunks)
            {
                copy.Hunks = [];
                foreach (var hunk in hunks)
                {
                    var kept = new List<string>();
                    foreach (var line in hunk.Lines)
                    {
                        if (lines >= MaxLines || chars + line.Length > MaxChars)
                        {
                            copy.Truncated = true;
                            break;
                        }

                        kept.Add(line);
                        lines++;
                        chars += line.Length;
                    }

                    if (kept.Count > 0)
                    {
                        copy.Hunks.Add(new ToolFileHunk
                        {
                            OldStart = hunk.OldStart, OldLines = hunk.OldLines, NewStart = hunk.NewStart, NewLines = hunk.NewLines,
                            Lines = kept
                        });
                    }

                    if (copy.Truncated)
                    {
                        break;
                    }
                }
            }

            copy.OldText = Take(change.OldText);
            copy.NewText = Take(change.NewText);
            capped.Add(copy);

            string? Take(string? text)
            {
                if (text is null)
                {
                    return null;
                }

                var room = Math.Max(0, MaxChars - chars);
                var lineRoom = Math.Max(0, MaxLines - lines);
                var cut = lineRoom == 0 ? string.Empty : text.Length <= room ? text : text[..room];
                var lineCount = 0;
                for (var i = 0; i < cut.Length; i++)
                {
                    if (cut[i] != '\n')
                    {
                        continue;
                    }

                    lineCount++;
                    if (lineCount >= lineRoom)
                    {
                        cut = cut[..i];
                        break;
                    }
                }

                if (cut.Length < text.Length)
                {
                    copy.Truncated = true;
                }

                chars += cut.Length;
                lines += Math.Min(lineCount, lineRoom);
                return cut;
            }
        }

        return capped;
    }
}

/// <summary>A changed line range of a file (<see cref="ToolFileChange.Hunks"/>), unified-diff style.</summary>
public sealed class ToolFileHunk
{
    /// <summary>First line of the range in the old file (1-based; 0 for a file that did not exist).</summary>
    public int OldStart { get; set; }

    /// <summary>Lines of the range in the old file.</summary>
    public int OldLines { get; set; }

    /// <summary>First line of the range in the new file (1-based).</summary>
    public int NewStart { get; set; }

    /// <summary>Lines of the range in the new file.</summary>
    public int NewLines { get; set; }

    /// <summary>The range's lines, each starting with <c>' '</c> (unchanged), <c>'+'</c> (added) or <c>'-'</c> (removed).</summary>
    public List<string> Lines { get; set; } = [];
}
