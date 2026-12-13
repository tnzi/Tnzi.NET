namespace Tnzi.AI.Cli.Dispatch;

/// <summary>
/// 续接的会话里常驻说明变了时，写进下一轮上下文开头的那段变更说明：加了哪些段落、去掉了哪些。
/// </summary>
/// <remarks>
/// <para>
/// 按段落比（空行分段、去掉首尾空白）：说明通常是一份份规则拼起来的，加一条规则就是多一段，改一条就是去掉旧段、加上新段。
/// 只是段落换了次序不算变。
/// </para>
/// <para>
/// 说明在会话开始时定下的 CLI（<see cref="CliInstructionsRefresh.KeptFromSessionStart"/>）里，这段话是新增内容到达模型的唯一途径，
/// 所以新增的段落原文写出（超出 <see cref="AddedBudget"/> 时请 agent 读完整的说明文件）；每次启动都收到新说明的 CLI 已经在系统提示里有了全文，
/// 新增段落只写开头一行作提示。去掉的段落都只写开头。
/// </para>
/// </remarks>
internal static class CliInstructionChanges
{
    /// <summary>变更说明里新增段落原文的总字符上限。</summary>
    internal const int AddedBudget = 6_000;

    /// <summary>只写开头时每段最多多少字符。</summary>
    internal const int HeadlineLength = 160;

    /// <summary>
    /// 这一轮的变更说明；没变、或没有可比的前一份（每次启动都收到说明的 CLI 上前一份不知道）时为 null。
    /// </summary>
    /// <param name="previous">会话上一轮生效的说明；null = 那一轮没有说明（或不知道）。</param>
    /// <param name="current">这一轮的说明；null = 没有。</param>
    /// <param name="refresh">CLI 续接时用哪一份说明。</param>
    /// <param name="currentFilePath">这一轮说明的完整文件（执行目标上的路径），新增内容太长时请 agent 去读；没有时为 null。</param>
    internal static string? Describe(string? previous, string? current, CliInstructionsRefresh refresh, string? currentFilePath)
    {
        var kept = refresh == CliInstructionsRefresh.KeptFromSessionStart;
        if (previous is null && !kept)
        {
            // 每次启动都收到说明：前一份不知道（这项功能之前的轮次）时，新的全文已在系统提示里，不再复述
            return null;
        }

        var before = SplitBlocks(previous);
        var after = SplitBlocks(current);
        var beforeSet = new HashSet<string>(before, StringComparer.Ordinal);
        var afterSet = new HashSet<string>(after, StringComparer.Ordinal);
        var added = after.Where(b => !beforeSet.Contains(b)).Distinct(StringComparer.Ordinal).ToList();
        var removed = before.Where(b => !afterSet.Contains(b)).Distinct(StringComparer.Ordinal).ToList();
        if (added.Count == 0 && removed.Count == 0)
        {
            return null;
        }

        var note = new StringBuilder();
        note.Append("NOTE: the standing instructions for this conversation changed since your previous turn. ");
        note.AppendLine(kept
            ? "Your session still holds the version it started with, so the changes are given here; from now on follow the instructions with these changes applied."
            : "Your instructions already hold the current version; earlier turns of this conversation followed the old one, so do not carry on a pattern from them that the change replaces.");

        if (added.Count > 0)
        {
            note.AppendLine().AppendLine("Added:");
            var addedLength = added.Sum(b => b.Length);
            if (kept && addedLength <= AddedBudget)
            {
                note.AppendLine("<added-instructions>")
                    .AppendJoin(Environment.NewLine + Environment.NewLine, added).AppendLine()
                    .AppendLine("</added-instructions>");
            }
            else
            {
                foreach (var block in added)
                {
                    note.Append("- ").AppendLine(Headline(block));
                }

                if (kept)
                {
                    note.AppendLine(currentFilePath is null
                        ? "(The added text is too long to repeat here.)"
                        : $"(The added text is too long to repeat here: read the full current instructions in `{currentFilePath}` before you go on.)");
                }
            }
        }

        if (removed.Count > 0)
        {
            note.AppendLine().AppendLine("No longer in effect (do not follow these any more):");
            foreach (var block in removed)
            {
                note.Append("- ").AppendLine(Headline(block));
            }
        }

        return note.ToString().TrimEnd();
    }

    /// <summary>按空行分段，每段去掉首尾空白，丢掉空段。</summary>
    internal static List<string> SplitBlocks(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return [];
        }

        var blocks = new List<string>();
        var current = new StringBuilder();
        foreach (var raw in text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n'))
        {
            if (raw.Trim().Length == 0)
            {
                Flush();
                continue;
            }

            current.Append(current.Length == 0 ? string.Empty : "\n").Append(raw.TrimEnd());
        }

        Flush();
        return blocks;

        void Flush()
        {
            var block = current.ToString().Trim();
            if (block.Length > 0)
            {
                blocks.Add(block);
            }

            current.Clear();
        }
    }

    /// <summary>一段的开头一行（过长时截断）。</summary>
    private static string Headline(string block)
    {
        var line = block.Split('\n', 2)[0].Trim();
        var more = block.Contains('\n', StringComparison.Ordinal);
        if (line.Length > HeadlineLength)
        {
            return line[..HeadlineLength] + " …";
        }

        return more ? line + " …" : line;
    }
}
