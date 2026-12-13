namespace Tnzi.AI.Cli.Dispatch;

/// <summary>
/// 分叉出来的线程（<c>IChatThreadFork</c>）还没有自己的会话时，它的一轮从哪里接上：源线程里分叉点那一轮的会话与条目，
/// 以及接不上时交给 agent 的一段历史摘录。
/// </summary>
/// <remarks>
/// <para>
/// 只在这一轮排在复制过来的历史之后（<see cref="AgentThread.ForkPointOrder"/> 仍在、这一轮的用户消息在它之后）时才有：
/// 回退或编辑删到复制过来的消息时线程清掉了分叉点，那时源会话里有新线程已经没有的轮次，不能再接。
/// </para>
/// <para>
/// 源运行只取同一 Agent、同一派出者、以 <c>Completed</c> 结束、写下分叉点那条回答的那一次（与续接同一条第二道门）。
/// 找不到它（源线程那一轮不是外部运行、运行行被清理）时没有会话可接，只有历史摘录。
/// </para>
/// </remarks>
internal static class CliForkOrigin
{
    /// <summary>历史摘录最多带多少字符（不含说明）。从最新的消息往回取，取不下的更早的消息省略并说明。</summary>
    internal const int HandoffBudget = 24_000;

    /// <summary>摘录里单条消息最多带多少字符。</summary>
    internal const int MessageBudget = 4_000;

    /// <param name="SessionId">源会话；没有可接的会话时为 null。</param>
    /// <param name="SessionEntryId">源会话里分叉点那一轮结束的条目；没有时为 null。</param>
    /// <param name="Handoff">接不上源会话时加进这一轮上下文的历史摘录。</param>
    internal sealed record Origin(string? SessionId, string? SessionEntryId, string Handoff);

    /// <summary>这一轮的分叉来源；线程不是分叉出来的、或分叉点已经不在这一轮之前时为 null。</summary>
    internal static async Task<Origin?> FindAsync(
        IServiceProvider services, IRepository<CliRun, Guid> runRepository, CliRun run, CancellationToken cancellationToken)
    {
        if (run.ThreadId is not { } threadId || run.UserMessageId is not { } messageId
            || services.GetService<IRepository<AgentThread, Guid>>() is not { } threads
            || services.GetService<IRepository<AgentThreadMessage, Guid>>() is not { } messages)
        {
            return null;
        }

        // 只按主键查、不比租户列：线程 id 来自这条运行，本身就把范围钉住了
        var fork = await threads.AsQueryable()
            .IgnoreQueryFilters()
            .Where(t => t.Id == threadId && t.ForkedFromThreadId != null && t.ForkPointOrder != null)
            .Select(t => new { SourceThreadId = t.ForkedFromThreadId!.Value, t.ForkedFromMessageId, ForkPointOrder = t.ForkPointOrder!.Value })
            .FirstOrDefaultAsync(cancellationToken);
        if (fork is null)
        {
            return null;
        }

        var currentOrder = await messages.AsQueryable()
            .IgnoreQueryFilters()
            .Where(m => m.Id == messageId && m.ThreadId == threadId)
            .Select(m => (int?)m.Order)
            .FirstOrDefaultAsync(cancellationToken);
        if (currentOrder is not { } order || order <= fork.ForkPointOrder)
        {
            return null;
        }

        var agentId = run.AgentId;
        var creatorId = run.CreatorId;
        var source = fork.ForkedFromMessageId is { } sourceMessageId
            ? await runRepository.AcrossTenants()
                .Where(r => r.ThreadId == fork.SourceThreadId
                            && r.AssistantMessageId == sourceMessageId
                            && r.Status == CliRunStatus.Completed
                            && r.AgentId == agentId
                            && r.ProviderSessionId != null
                            && (creatorId == null || r.CreatorId == creatorId))
                .OrderByDescending(r => r.CompletedAt)
                .Select(r => new { r.ProviderSessionId, r.ProviderSessionEntryId })
                .FirstOrDefaultAsync(cancellationToken)
            : null;

        var history = await messages.AsQueryable()
            .IgnoreQueryFilters()
            .Where(m => m.ThreadId == threadId && m.Order <= fork.ForkPointOrder
                        && (m.Role == MessageRole.User || m.Role == MessageRole.Assistant))
            .OrderBy(m => m.Order)
            .Select(m => new HistoryLine(m.Role, m.Content))
            .ToListAsync(cancellationToken);

        return new Origin(source?.ProviderSessionId, source?.ProviderSessionEntryId, ComposeHandoff(history));
    }

    /// <param name="Role">user / assistant</param>
    /// <param name="Content">正文</param>
    internal sealed record HistoryLine(string Role, string Content);

    /// <summary>
    /// 历史摘录：说明这是分叉出来的对话，再按时间先后列出复制过来的用户消息与回答。
    /// 超出预算时从最新的往回取，省略更早的并说明省略了几条；单条过长时截头留尾之前的部分。
    /// </summary>
    internal static string ComposeHandoff(IReadOnlyList<HistoryLine> history)
    {
        var kept = new List<string>();
        var used = 0;
        for (var i = history.Count - 1; i >= 0; i--)
        {
            var line = history[i];
            var text = line.Content.Trim();
            if (text.Length == 0)
            {
                continue;
            }

            if (text.Length > MessageBudget)
            {
                text = text[..MessageBudget] + " …";
            }

            var entry = $"[{line.Role}]{Environment.NewLine}{text}";
            if (used + entry.Length > HandoffBudget && kept.Count > 0)
            {
                break;
            }

            kept.Add(entry);
            used += entry.Length;
        }

        kept.Reverse();
        var omitted = history.Count(h => h.Content.Trim().Length > 0) - kept.Count;

        var notice = new StringBuilder();
        notice.Append("NOTE: this conversation was forked from an earlier one, and that conversation's session could not be ")
            .Append("continued here, so you do not have it in your history. What was said up to the fork point is below, oldest first");
        notice.Append(omitted > 0 ? $" ({omitted} earlier message(s) left out for length)." : ".");
        notice.AppendLine(" Continue from it as the same conversation, and say so if the user refers to something it does not show.")
            .AppendLine("<forked-conversation>")
            .AppendJoin(Environment.NewLine + Environment.NewLine, kept).AppendLine()
            .Append("</forked-conversation>");
        return notice.ToString();
    }

    /// <summary>把历史摘录加到这一轮上下文的尾部；已经加过时不再加。</summary>
    internal static string AppendHandoff(string? perTurnContext, string handoff)
    {
        if (string.IsNullOrWhiteSpace(perTurnContext))
        {
            return handoff;
        }

        return perTurnContext.Contains(handoff, StringComparison.Ordinal)
            ? perTurnContext
            : perTurnContext + Environment.NewLine + Environment.NewLine + handoff;
    }
}
