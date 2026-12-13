namespace Tnzi.AI.Cli.Dispatch;

/// <summary>
/// 远程执行目标的忙碌状态：使用方说目标还活着、只是忙（<see cref="CliActivationResult.Busy"/>）时记在运行时行上，
/// 唤起与重新附着的期限据此延长到 <c>AI:Cli:Activation:BusyTimeout</c>。
/// </summary>
/// <remarks>
/// <para>
/// 状态是三列：<see cref="Entities.CliRuntime.BusySince"/>（这一段的开始，只写一次）、<see cref="Entities.CliRuntime.BusyReportedAt"/>
/// （最近一次回答）、<see cref="Entities.CliRuntime.BusyReason"/>。「仍在忙」= 开始过且最近一次回答在
/// <see cref="CliActivationOptions.BusyFreshness"/> 之内：使用方一不再这么说（唤起出错、副本都停了），期限就回到原样，而不是一直被延长。
/// </para>
/// <para>
/// 开始与结束各由一条条件更新判定（开始以 <c>BusySince</c> 为 null 为条件，结束以它不为 null 为条件），受影响 1 行的副本向在等这个目标的每条运行
/// 发布 <see cref="CliRunTargetBusyChangedEvent"/>；多个副本、每轮的重复回答都不重复发。
/// </para>
/// </remarks>
internal static class CliTargetBusyState
{
    /// <summary>原因的长度上限（与列宽一致）。</summary>
    internal const int ReasonMaxLength = 500;

    /// <summary>运行时此刻是否仍按忙对待：是则返回使用方给的原因，否则 null。</summary>
    internal static string? ReportedBusy(Entities.CliRuntime runtime, DateTime now, CliAgentOptions options)
        => runtime.BusySince is not null && runtime.BusyReportedAt is { } reportedAt && reportedAt >= FreshAfter(now, options)
            ? runtime.BusyReason ?? string.Empty
            : null;

    /// <summary>最近一次回答不早于它，才算仍在忙。</summary>
    internal static DateTime FreshAfter(DateTime now, CliAgentOptions options)
        => now - options.Activation.BusyFreshness(options.PollInterval);

    /// <summary>
    /// 记下使用方这一次说目标忙。从不忙变成忙时，向在等它的运行发布 <see cref="CliRunTargetBusyChangedEvent"/>（<c>Busy = true</c>）。
    /// </summary>
    internal static async Task MarkBusyAsync(
        IServiceProvider services, Guid runtimeId, string targetId, string reason, DateTime now, ILogger logger)
    {
        var runtimes = services.GetRequiredService<IRepository<Entities.CliRuntime, Guid>>();
        var trimmed = reason.Length > ReasonMaxLength ? reason[..ReasonMaxLength] : reason;

        var began = await runtimes.AsQueryable()
            .Where(rt => rt.Id == runtimeId && rt.BusySince == null)
            .ExecuteUpdateAsync(s => s
                .SetProperty(rt => rt.BusySince, (DateTime?)now)
                .SetProperty(rt => rt.BusyReportedAt, (DateTime?)now)
                .SetProperty(rt => rt.BusyReason, trimmed), CancellationToken.None);

        if (began == 0)
        {
            await runtimes.AsQueryable()
                .Where(rt => rt.Id == runtimeId && rt.BusySince != null)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(rt => rt.BusyReportedAt, (DateTime?)now)
                    .SetProperty(rt => rt.BusyReason, trimmed), CancellationToken.None);
            return;
        }

        logger.LogWarning(
            "Execution target {TargetId} is reported alive but busy ({Reason}); CLI runs waiting for it keep waiting", targetId, trimmed);
        await PublishAsync(services, runtimeId, targetId, busy: true, trimmed, now, logger);
    }

    /// <summary>
    /// 目标不再按忙对待（上线了，或使用方改答 Started / Refused，或这一轮等待结束）。原本在忙时，向在等它的运行发布
    /// <see cref="CliRunTargetBusyChangedEvent"/>（<c>Busy = false</c>）。
    /// </summary>
    internal static async Task ClearAsync(IServiceProvider services, Guid runtimeId, string targetId, DateTime now, ILogger logger)
    {
        var runtimes = services.GetRequiredService<IRepository<Entities.CliRuntime, Guid>>();
        var cleared = await runtimes.AsQueryable()
            .Where(rt => rt.Id == runtimeId && rt.BusySince != null)
            .ExecuteUpdateAsync(s => s
                .SetProperty(rt => rt.BusySince, (DateTime?)null)
                .SetProperty(rt => rt.BusyReportedAt, (DateTime?)null)
                .SetProperty(rt => rt.BusyReason, (string?)null), CancellationToken.None);

        if (cleared == 0)
        {
            return;
        }

        logger.LogInformation("Execution target {TargetId} is no longer reported busy", targetId);
        await PublishAsync(services, runtimeId, targetId, busy: false, reason: null, now, logger);
    }

    /// <summary>
    /// 在等这个运行时的运行：排队中的，以及等着接回进程的（仍是 Running、带句柄、没有服务端在驱动它）。
    /// </summary>
    internal static IQueryable<CliRun> WaitingRuns(IQueryable<CliRun> runs, Guid runtimeId, DateTime now)
        => runs.Where(r => r.CliRuntimeId == runtimeId
                           && ((r.Status == CliRunStatus.Queued && !r.CancelRequested)
                               || (r.Status == CliRunStatus.Running && r.ReattachHandle != null
                                   && (r.DetachedAt != null || (r.LeaseExpiresAt != null && r.LeaseExpiresAt < now)))));

    private static async Task PublishAsync(
        IServiceProvider services, Guid runtimeId, string targetId, bool busy, string? reason, DateTime now, ILogger logger)
    {
        if (services.GetService<IEventBus>() is not { } eventBus)
        {
            return;
        }

        // 读整行而不是投影：多租户关闭时 TenantId 不在模型里，投影它的查询翻译不了
        var runs = await WaitingRuns(services.GetRequiredService<IRepository<CliRun, Guid>>().AcrossTenants(), runtimeId, now)
            .ToListAsync(CancellationToken.None);

        foreach (var run in runs)
        {
            try
            {
                await eventBus.PublishAsync(new CliRunTargetBusyChangedEvent
                {
                    // 显式写运行的租户：队列循环跑在没有租户的作用域里
                    TenantId = run.TenantId,
                    RunId = run.Id,
                    AgentId = run.AgentId,
                    ThreadId = run.ThreadId,
                    UserId = run.CreatorId,
                    TargetId = targetId,
                    Busy = busy,
                    Reason = reason
                }, CancellationToken.None);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Could not publish that the execution target of CLI run {RunId} is {State}",
                    run.Id, busy ? "busy" : "no longer busy");
            }
        }
    }
}
