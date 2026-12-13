using Tnzi.AI.Engine;

namespace Tnzi.AI.Cli.Dispatch;

/// <summary>
/// 对话换到另一个 CLI 时交给它的历史：最近几轮的用户消息与回答原文（在预算内），工具调用压成一行一个，
/// 完整档（<see cref="CliHandoffLevel.Full"/>）另把整段对话写成一个文件，摘录里给出它的路径。
/// </summary>
/// <remarks>
/// <para>
/// 历史取自线程里存下的消息，而不是哪个 CLI 的会话存档：线程才是用户看到的那段对话（回退、编辑之后也一样），
/// 而且与哪个 CLI 答的无关。
/// </para>
/// <para>
/// 预算从最新的一轮往回取：一轮放不下就停，更早的轮次省略并说明省略了几轮。单条消息过长时留头留尾（结论多在回答末尾）；
/// 最新的一轮总在，本身超出预算时截到预算以内。所以无论对话多长，摘录都不超过 <see cref="Budget"/> 加一段固定的说明。
/// </para>
/// </remarks>
internal static class CliHistoryExcerpt
{
    /// <summary>摘录里各轮合计最多多少字符（不含说明）。</summary>
    internal const int Budget = 16_000;

    /// <summary>单条消息最多多少字符；超出时留头 <see cref="MessageHead"/>、留尾其余。</summary>
    internal const int MessageBudget = 4_000;

    private const int MessageHead = 1_500;

    /// <summary>一轮最多列几个工具调用；更多的只说还有几个。</summary>
    internal const int ToolLinesPerTurn = 12;

    /// <summary>一个工具调用那一行的摘要最多多少字符。</summary>
    internal const int ToolLineLength = 160;

    /// <summary>完整对话文件所在的子目录（元数据目录下）。</summary>
    internal const string DirectoryName = "handoff";

    /// <summary>工具入参里按先后取哪一项当摘要：它们最能说明一次调用做了什么。</summary>
    private static readonly string[] SummaryKeys =
        ["file_path", "path", "command", "pattern", "query", "url", "description", "prompt", "skill"];

    /// <param name="Role">user / assistant</param>
    /// <param name="Content">正文</param>
    /// <param name="ToolCalls">回答里的工具调用（<see cref="ToolCallDetail"/> 列表的 JSON）</param>
    internal sealed record Message(string Role, string Content, string? ToolCalls);

    /// <summary>一轮：一条用户消息与它之后的回答（线程开头没有用户消息的回答自成一轮）。</summary>
    internal sealed record Turn(string? User, IReadOnlyList<Message> Replies);

    /// <param name="Text">交给 agent 的原文摘录（按时间先后）</param>
    /// <param name="Turns">摘录里有几轮</param>
    /// <param name="Omitted">放不下而省略的更早轮数</param>
    internal sealed record Excerpt(string Text, int Turns, int Omitted);

    /// <summary>按用户消息把线程消息分成轮；只看用户消息与回答。</summary>
    internal static IReadOnlyList<Turn> GroupTurns(IEnumerable<Message> messages)
    {
        var turns = new List<Turn>();
        string? user = null;
        var replies = new List<Message>();
        var open = false;

        foreach (var message in messages)
        {
            if (message.Role == MessageRole.User)
            {
                if (open)
                {
                    turns.Add(new Turn(user, replies));
                }

                user = message.Content;
                replies = [];
                open = true;
            }
            else if (message.Role == MessageRole.Assistant)
            {
                replies.Add(message);
                open = true;
            }
        }

        if (open)
        {
            turns.Add(new Turn(user, replies));
        }

        return turns;
    }

    /// <summary>最近几轮的原文摘录，按时间先后，不超过 <paramref name="budget"/>。</summary>
    internal static Excerpt Compose(IReadOnlyList<Turn> turns, int budget = Budget)
    {
        var kept = new List<string>();
        var used = 0;
        for (var i = turns.Count - 1; i >= 0; i--)
        {
            var text = RenderTurn(turns[i], compact: true);
            if (kept.Count > 0 && used + text.Length > budget)
            {
                break;
            }

            if (text.Length > budget)
            {
                text = Shorten(text, budget);
            }

            kept.Add(text);
            used += text.Length;
        }

        kept.Reverse();
        return new Excerpt(string.Join(Environment.NewLine + Environment.NewLine, kept), kept.Count, turns.Count - kept.Count);
    }

    /// <summary>整段对话（完整档写进文件的那一份）：每条消息全文，工具调用全部列出，仍是一行一个。</summary>
    internal static string Transcript(IReadOnlyList<Turn> turns)
    {
        var text = new StringBuilder();
        text.AppendLine("# Conversation so far").AppendLine();
        for (var i = 0; i < turns.Count; i++)
        {
            text.AppendLine($"## Turn {i + 1}").AppendLine();
            text.AppendLine(RenderTurn(turns[i], compact: false)).AppendLine();
        }

        return text.ToString();
    }

    /// <summary>
    /// 换到另一个 CLI 的那一轮的说明与摘录：之前谁答的、这里是最近几轮、更早的在哪里。
    /// </summary>
    internal static string DescribeSwitch(string fromName, string toName, Excerpt excerpt, string? transcriptPath)
    {
        var text = new StringBuilder();
        text.Append($"NOTE: until now this conversation was carried on with {fromName}; from this turn on it continues with you ({toName}), ")
            .Append("so its earlier turns are not in your history. ");
        AppendExcerptIntro(text, excerpt, transcriptPath);
        text.AppendLine("<earlier-conversation>")
            .AppendLine(excerpt.Text)
            .Append("</earlier-conversation>").AppendLine()
            .Append("Continue from it as the same conversation. The working directory already holds what those turns changed; ")
            .Append("check the current state rather than assuming it. If the user refers to something the excerpt does not show, ")
            .Append(transcriptPath is null ? "say so." : "look it up in that file.");
        return text.ToString();
    }

    /// <summary>
    /// 换回之前用过的 CLI、续接它自己的会话时：它不在期间别的 CLI 答的那几轮。
    /// </summary>
    internal static string DescribeCatchUp(string otherName, string toName, Excerpt excerpt, string? transcriptPath)
    {
        var text = new StringBuilder();
        text.Append($"NOTE: you ({toName}) are continuing your earlier session of this conversation. While you were away, ")
            .Append($"it went on with {otherName} for {excerpt.Turns + excerpt.Omitted} turn(s), which are not in your history. ");
        AppendExcerptIntro(text, excerpt, transcriptPath);
        text.AppendLine("<missed-turns>")
            .AppendLine(excerpt.Text)
            .Append("</missed-turns>").AppendLine()
            .Append("Continue from where those turns left off, not from where you stopped. The working directory already holds ")
            .Append("what they changed; check the current state rather than assuming it.");
        return text.ToString();
    }

    /// <summary>界面上显示的那一行。</summary>
    internal static string Headline(string fromName, string toName, int turns, bool resumed)
    {
        if (!resumed)
        {
            return $"Switched from {fromName} to {toName}, handed over the last {turns} turn(s).";
        }

        return turns == 0
            ? $"Switched back from {fromName} to {toName}, continuing its earlier session."
            : $"Switched back from {fromName} to {toName}, continuing its earlier session with the {turns} turn(s) it missed.";
    }

    private static void AppendExcerptIntro(StringBuilder text, Excerpt excerpt, string? transcriptPath)
    {
        text.Append(excerpt.Omitted > 0
            ? $"The last {excerpt.Turns} turn(s) are below, oldest first ({excerpt.Omitted} earlier turn(s) left out for length)"
            : "They are below, oldest first");
        text.Append("; tool calls are reduced to one line each.");
        if (transcriptPath is not null)
        {
            text.Append($" The whole conversation, every message in full, is in `{transcriptPath}`: read it when you need an earlier turn or a detail left out here.");
        }

        text.AppendLine();
    }

    private static string RenderTurn(Turn turn, bool compact)
    {
        var text = new StringBuilder();
        if (!string.IsNullOrWhiteSpace(turn.User))
        {
            text.AppendLine("[user]").AppendLine(Fit(turn.User.Trim(), compact));
        }

        foreach (var reply in turn.Replies)
        {
            var calls = ToolLines(reply.ToolCalls, compact ? ToolLinesPerTurn : int.MaxValue);
            if (calls.Count > 0)
            {
                text.AppendLine("[assistant tool calls]");
                foreach (var call in calls)
                {
                    text.AppendLine(call);
                }
            }

            if (!string.IsNullOrWhiteSpace(reply.Content))
            {
                text.AppendLine("[assistant]").AppendLine(Fit(reply.Content.Trim(), compact));
            }
        }

        return text.ToString().TrimEnd();
    }

    /// <summary>回答里主 agent 自己的工具调用，一行一个（子 agent 的调用算在派出它的那一次里）；超出 <paramref name="limit"/> 的只说还有几个。</summary>
    internal static List<string> ToolLines(string? toolCallsJson, int limit = ToolLinesPerTurn)
    {
        if (string.IsNullOrWhiteSpace(toolCallsJson))
        {
            return [];
        }

        List<ToolCallDetail>? calls;
        try
        {
            calls = JsonSerializer.Deserialize<List<ToolCallDetail>>(toolCallsJson, TnziJsonDefaults.Options);
        }
        catch (JsonException)
        {
            return [];
        }

        var own = calls?.Where(c => c.ParentId is null && !string.IsNullOrWhiteSpace(c.Name)).ToList() ?? [];
        var lines = own.Take(limit).Select(ToolLine).ToList();
        if (own.Count > limit)
        {
            lines.Add($"- … and {own.Count - limit} more call(s)");
        }

        return lines;
    }

    private static string ToolLine(ToolCallDetail call)
    {
        var line = new StringBuilder("- ").Append(call.Name);
        if (Summary(call.Input) is { } summary)
        {
            line.Append(": ").Append(summary);
        }

        if (!call.IsSuccess || call.Status == ToolCallStatuses.Failed)
        {
            line.Append(" (failed)");
        }

        return line.ToString();
    }

    private static string? Summary(JsonElement? input)
    {
        if (input is not { ValueKind: JsonValueKind.Object } value)
        {
            return null;
        }

        string? text = null;
        foreach (var key in SummaryKeys)
        {
            if (value.TryGetProperty(key, out var property) && property.ValueKind == JsonValueKind.String)
            {
                text = property.GetString();
                break;
            }
        }

        text ??= value.EnumerateObject()
            .Where(p => p.Value.ValueKind == JsonValueKind.String)
            .Select(p => p.Value.GetString())
            .FirstOrDefault(s => !string.IsNullOrWhiteSpace(s));
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var oneLine = string.Join(' ', text.Split((char[])['\r', '\n', '\t'], StringSplitOptions.RemoveEmptyEntries)).Trim();
        return oneLine.Length <= ToolLineLength ? oneLine : oneLine[..ToolLineLength] + " …";
    }

    private static string Fit(string text, bool compact)
        => compact && text.Length > MessageBudget ? Shorten(text, MessageBudget) : text;

    /// <summary>留头留尾，中间标出省略：结论与决定多在一段话的末尾。</summary>
    private static string Shorten(string text, int length)
    {
        const string gap = "\n[…]\n";
        var head = Math.Min(MessageHead, length / 3);
        var tail = length - head - gap.Length;
        return text[..head] + gap + text[^tail..];
    }
}
