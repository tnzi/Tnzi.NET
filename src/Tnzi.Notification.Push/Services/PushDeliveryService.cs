using System.Data.Common;

namespace Tnzi.Notification.Push.Services;

/// <inheritdoc cref="IPushDeliveryService"/>
public class PushDeliveryService : ApplicationService, IPushDeliveryService
{
    /// <summary>后台每轮最多处理几条到期的推迟推送。</summary>
    internal const int DeferralBatchSize = 100;

    private readonly IRepository<PushDevice, Guid> _devices;
    private readonly IRepository<PushDelivery, Guid> _deliveries;
    private readonly IRepository<PushDeferral, Guid> _deferrals;
    private readonly IPushPresenceGate _gate;
    private readonly INotificationProviderResolver _providers;
    private readonly IOptionsMonitor<NotificationPushOptions> _options;

    public PushDeliveryService(
        IServiceProvider serviceProvider,
        IRepository<PushDevice, Guid> devices,
        IRepository<PushDelivery, Guid> deliveries,
        IRepository<PushDeferral, Guid> deferrals,
        IPushPresenceGate gate,
        INotificationProviderResolver providers,
        IOptionsMonitor<NotificationPushOptions> options)
        : base(serviceProvider)
    {
        _devices = Check.NotNull(devices);
        _deliveries = Check.NotNull(deliveries);
        _deferrals = Check.NotNull(deferrals);
        _gate = Check.NotNull(gate);
        _providers = Check.NotNull(providers);
        _options = Check.NotNull(options);
    }

    private NotificationPushOptions Options => _options.CurrentValue;

    /// <inheritdoc />
    public async Task<Result<PushSendResult>> SendAsync(PushSendRequest request, CancellationToken cancellationToken = default)
    {
        Check.NotNull(request);

        if (!PushTag.TryValidate(request.Tag, out var tagFailure))
            return Fail<PushSendResult>(tagFailure!, 400);

        if (request.Content == null)
            return Fail<PushSendResult>("Push content is required.", 400);

        var reserved = request.Content.Data?.Keys.Where(PushDataKeys.All.Contains).ToList();
        if (reserved is { Count: > 0 })
        {
            return Fail<PushSendResult>(
                $"Push data key '{reserved[0]}' is reserved by the framework ({string.Join(", ", PushDataKeys.All)}).", 400);
        }

        var userIds = request.UserIds?.Where(id => id != Guid.Empty).Distinct().ToList() ?? [];
        var deviceIds = request.DeviceIds?.Where(id => id != Guid.Empty).Distinct().ToList() ?? [];
        if (userIds.Count == 0 && deviceIds.Count == 0)
            return Fail<PushSendResult>("Name at least one user or device to send the push to.", 400);

        var sender = _providers.Resolve<IPushSender>(request.ProviderKey);
        if (sender == null)
            return Fail<PushSendResult>($"No push sender is registered for provider '{request.ProviderKey ?? NotificationProviderKeys.Default}'.", 400);

        var now = DateTime.UtcNow;
        var result = new PushSendResult();
        var targets = await ResolveTargetsAsync(userIds, deviceIds, now, result, cancellationToken);

        var deferrals = new List<PushDeferral>();
        foreach (var device in targets)
        {
            var decision = await AskGateAsync(new PushGateContext(request.Tag, device.Id, device.UserId, device.Platform, now, Attempt: 1), cancellationToken);
            var dueAt = DueAtOf(decision, requestedAt: now, now);

            if (decision.Verdict == PushGateVerdict.Skip)
            {
                result.Devices.Add(new PushDeviceSendOutcome { DeviceId = device.Id, UserId = device.UserId, Status = PushDeviceSendStatus.Skipped });
                continue;
            }

            if (dueAt != null)
            {
                deferrals.Add(NewDeferral(request, device, now, dueAt.Value, attempt: 1));
                result.Devices.Add(new PushDeviceSendOutcome { DeviceId = device.Id, UserId = device.UserId, Status = PushDeviceSendStatus.Deferred, DueAt = dueAt });
                continue;
            }

            result.Devices.Add(await DeliverAsync(sender, device, request.Tag, request.Content, request.ProviderKey, cancellationToken));
        }

        if (deferrals.Count > 0)
            await _deferrals.InsertManyAsync(deferrals, cancellationToken);

        return Ok(result);
    }

    /// <summary>
    /// 按用户与设备 Id 解析出这次要发的设备（去重，跳过租约过期的），并把解析不到的报进 <paramref name="result"/>。
    /// </summary>
    private async Task<List<PushDevice>> ResolveTargetsAsync(
        List<Guid> userIds, List<Guid> deviceIds, DateTime now, PushSendResult result, CancellationToken cancellationToken)
    {
        var active = PushDeviceLease.ActiveAt(now, Options.LeaseDuration);
        var targets = new Dictionary<Guid, PushDevice>();

        if (userIds.Count > 0)
        {
            var owned = await _devices.AsQueryable().AsNoTracking()
                .Where(d => d.UserId.HasValue && userIds.Contains(d.UserId.Value))
                .Where(active)
                .ToListAsync(cancellationToken);

            foreach (var device in owned)
                targets[device.Id] = device;

            result.UsersWithoutDevices.AddRange(userIds.Where(id => owned.All(d => d.UserId != id)));
        }

        if (deviceIds.Count > 0)
        {
            var named = await _devices.AsQueryable().AsNoTracking()
                .Where(d => deviceIds.Contains(d.Id))
                .Where(active)
                .ToListAsync(cancellationToken);

            foreach (var device in named)
                targets[device.Id] = device;

            result.DeviceIdsNotFound.AddRange(deviceIds.Where(id => named.All(d => d.Id != id)));
        }

        return targets.Values.ToList();
    }

    /// <summary>
    /// 问一次闸门；闸门抛异常时按「现在发」处理并记 Error。
    /// </summary>
    /// <remarks>
    /// ★ 失败开放：闸门是消费方的代码，它出错时把推送吞掉是没有症状的（没人知道本该收到一条），
    /// 多发一条则是看得见的。取消照常抛出。
    /// </remarks>
    private async Task<PushGateDecision> AskGateAsync(PushGateContext context, CancellationToken cancellationToken)
    {
        try
        {
            return await _gate.DecideAsync(context, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            Logger.LogError(ex, "Push presence gate {Gate} failed for device {DeviceId} (tag {Tag}); sending now.",
                _gate.GetType().Name, context.DeviceId, context.Tag);
            return PushGateDecision.SendNow;
        }
    }

    /// <summary>
    /// 闸门的回答换成「何时再问」：不推迟时为 <see langword="null"/>。
    /// </summary>
    /// <remarks>
    /// 推迟不越过 <c>RequestedAt + MaxDeferral</c>；已经到了那个上限仍答推迟的，按现在发处理（理由见 <see cref="NotificationPushOptions.MaxDeferral"/>）。
    /// </remarks>
    private DateTime? DueAtOf(PushGateDecision decision, DateTime requestedAt, DateTime now)
    {
        if (decision.Verdict != PushGateVerdict.Defer)
            return null;

        var limit = requestedAt + Options.MaxDeferral;
        if (now >= limit)
            return null;

        var dueAt = now + decision.Delay;
        return dueAt < limit ? dueAt : limit;
    }

    private static PushDeferral NewDeferral(PushSendRequest request, PushDevice device, DateTime requestedAt, DateTime dueAt, int attempt) => new()
    {
        Tag = request.Tag,
        DeviceId = device.Id,
        UserId = device.UserId,
        ProviderKey = request.ProviderKey,
        Title = request.Content.Title,
        Body = request.Content.Body,
        Link = request.Content.Link,
        DataJson = request.Content.Data is { Count: > 0 } data ? JsonSerializer.Serialize(data) : null,
        RequestedAt = requestedAt,
        DueAt = dueAt,
        Attempt = attempt,
    };

    /// <summary>
    /// 把一条带标签的推送发给一台设备；网关收下后记送达，并把附带上的已读标签记为已撤回。
    /// </summary>
    /// <remarks>
    /// <para>
    /// ★ <b>送达记录只在网关收下之后写</b>，失败的不写：撤回只该发给确实弹出过这条通知的设备。
    /// </para>
    /// <para>
    /// ★ 推送已经发出、记录却没写进去（存储失败）时，结果仍是 <see cref="PushDeviceSendStatus.Sent"/>：
    /// 那条通知确实送到了，报失败会让调用方重发一遍。代价是这台设备上的这一条以后撤不回，记 Error。
    /// </para>
    /// </remarks>
    private async Task<PushDeviceSendOutcome> DeliverAsync(
        IPushSender sender, PushDevice device, string tag, PushContent content, string? providerKey, CancellationToken cancellationToken)
    {
        var outcome = new PushDeviceSendOutcome { DeviceId = device.Id, UserId = device.UserId };

        var maxReadTags = Options.MaxReadTagsPerPush;
        var readPending = maxReadTags <= 0
            ? []
            : await _deliveries.AsQueryable()
                .Where(x => x.DeviceId == device.Id && x.ReadAt != null && x.DismissedAt == null && x.Tag != tag)
                .OrderByDescending(x => x.ReadAt)
                .Take(maxReadTags)
                .ToListAsync(cancellationToken);

        var data = new Dictionary<string, string>(content.Data ?? new Dictionary<string, string>()) { [PushDataKeys.Tag] = tag };
        if (readPending.Count > 0)
            data[PushDataKeys.ReadTags] = JsonSerializer.Serialize(readPending.Select(x => x.Tag));

        var sent = await sender.SendToAsync(device.Token, content with { Tag = tag, Data = data }, cancellationToken);
        if (!sent.Success)
        {
            outcome.Status = PushDeviceSendStatus.Failed;
            outcome.FailureReason = sent.FailureReason;
            return outcome;
        }

        outcome.Status = PushDeviceSendStatus.Sent;
        outcome.MessageId = sent.ExternalMessageId;

        var now = DateTime.UtcNow;
        var delivery = await _deliveries.FirstOrDefaultAsync(x => x.DeviceId == device.Id && x.Tag == tag, cancellationToken);
        var isNew = delivery == null;
        delivery ??= new PushDelivery { DeviceId = device.Id, Tag = tag };

        // 同一标签再发：设备上那条被新的替换，记录也回到「刚送达、未读」。
        delivery.UserId = device.UserId;
        delivery.ProviderKey = providerKey;
        delivery.DeliveredAt = now;
        delivery.ReadAt = null;
        delivery.DismissedAt = null;

        foreach (var read in readPending)
            read.DismissedAt = now;

        try
        {
            if (isNew)
                await _deliveries.InsertAsync(delivery, cancellationToken);
            else
                await _deliveries.UpdateAsync(delivery, cancellationToken);

            if (readPending.Count > 0)
                await _deliveries.UpdateManyAsync(readPending, cancellationToken);

            await _deliveries.SaveChangesAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is DbUpdateException or DbException or TimeoutException)
        {
            _deliveries.Discard(delivery);
            foreach (var read in readPending)
                _deliveries.Discard(read);

            Logger.LogError(ex, "Push for tag {Tag} reached device {DeviceId}, but its delivery record could not be stored; it cannot be dismissed later.",
                tag, device.Id);
        }

        return outcome;
    }

    /// <inheritdoc />
    public async Task<PushReadResultDto> MarkReadAsync(Guid userId, IReadOnlyCollection<string> tags, CancellationToken cancellationToken = default)
    {
        Check.NotNull(tags);

        var normalized = NormalizeTags(tags, out var failure);
        if (failure != null)
            throw new ArgumentException(failure, nameof(tags));

        return await MarkReadCoreAsync(userId, normalized, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<Result<PushReadResultDto>> MarkReadForCurrentUserAsync(MarkPushReadDto input, CancellationToken cancellationToken = default)
    {
        Check.NotNull(input);

        var normalized = NormalizeTags(input.Tags ?? [], out var failure);
        if (failure != null)
            return Fail<PushReadResultDto>(failure, 400);

        var userId = GetRequiredCurrentUser().Id!.Value;
        return Ok(await MarkReadCoreAsync(userId, normalized, cancellationToken));
    }

    private static List<string> NormalizeTags(IEnumerable<string> tags, out string? failure)
    {
        var normalized = tags.Select(t => t?.Trim() ?? string.Empty).Distinct(StringComparer.Ordinal).ToList();

        if (normalized.Count > PushDeliveryLimits.MaxTagsPerReadRequest)
        {
            failure = $"At most {PushDeliveryLimits.MaxTagsPerReadRequest} tags can be marked read at once.";
            return normalized;
        }

        foreach (var tag in normalized)
        {
            if (!PushTag.TryValidate(tag, out failure))
                return normalized;
        }

        failure = null;
        return normalized;
    }

    /// <summary>
    /// 标为已读的本体：取消推迟、记已读、向允许静默推送的设备发撤回。
    /// </summary>
    /// <remarks>
    /// <para>
    /// ★ <b>取消推迟是删行</b>，在记已读之前：推迟的那条到期时不必再判断「读过没有」，还在的就是没读过的。
    /// 也因此一个旧的已读不会挡住同一标签以后的新推送。
    /// </para>
    /// <para>
    /// ★ <b>撤回逐台串行发</b>，不并发：发送器在网关判令牌已死时会经设备服务退役那一行，与这里共用同一个
    /// DbContext，并发调用会在它上面撞「同一上下文上的第二个操作」。
    /// </para>
    /// <para>
    /// 撤回只发给：确实送达过（有送达记录）、还没撤回、设备仍在且租约有效、平台在 <c>SilentPushPlatforms</c> 里、
    /// 发送器支持静默撤回的。其余留给设备自己拉（下一条推送附带的已读标签、或已读标签查询）。
    /// </para>
    /// </remarks>
    private async Task<PushReadResultDto> MarkReadCoreAsync(Guid userId, List<string> tags, CancellationToken cancellationToken)
    {
        var result = new PushReadResultDto();
        if (tags.Count == 0)
            return result;

        var now = DateTime.UtcNow;

        // 裸 DELETE 要先并进工作单元的事务（见 IRepository.EnsureTransactionStartedAsync）。
        await _deferrals.EnsureTransactionStartedAsync(cancellationToken);
        result.DeferralsCancelled = await _deferrals.AsQueryable()
            .Where(d => d.UserId == userId && tags.Contains(d.Tag))
            .ExecuteDeleteAsync(cancellationToken);

        var deliveries = await _deliveries.AsQueryable()
            .Where(x => x.UserId == userId && tags.Contains(x.Tag) && (x.ReadAt == null || x.DismissedAt == null))
            .ToListAsync(cancellationToken);

        foreach (var delivery in deliveries.Where(x => x.ReadAt == null))
        {
            delivery.ReadAt = now;
            result.Marked++;
        }

        var undismissed = deliveries.Where(x => x.DismissedAt == null).ToList();
        if (undismissed.Count > 0)
        {
            var deviceIds = undismissed.Select(x => x.DeviceId).Distinct().ToList();
            var devices = await _devices.AsQueryable().AsNoTracking()
                .Where(d => deviceIds.Contains(d.Id))
                .Where(PushDeviceLease.ActiveAt(now, Options.LeaseDuration))
                .ToDictionaryAsync(d => d.Id, cancellationToken);

            var silentPlatforms = Options.SilentPushPlatforms ?? [];
            foreach (var delivery in undismissed)
            {
                // 设备已不在（登出、退役、过期）：那条通知无从撤回，也没有设备会来拉。
                if (!devices.TryGetValue(delivery.DeviceId, out var device))
                    continue;

                if (silentPlatforms.Contains(device.Platform)
                    && _providers.Resolve<IPushSender>(delivery.ProviderKey) is IPushControlSender control)
                {
                    var dismissed = await control.SendDismissAsync(device.Token, delivery.Tag, cancellationToken);
                    if (dismissed.Success)
                    {
                        delivery.DismissedAt = now;
                        result.DismissalsSent++;
                        continue;
                    }

                    Logger.LogWarning("Push dismissal for tag {Tag} to device {DeviceId} failed ({Reason}); the device will pick it up on its next push.",
                        delivery.Tag, device.Id, dismissed.FailureReason);
                }

                result.AwaitingDevice++;
            }
        }

        if (deliveries.Count > 0)
        {
            await _deliveries.UpdateManyAsync(deliveries, cancellationToken);
            await _deliveries.SaveChangesAsync(cancellationToken);
        }

        return result;
    }

    /// <inheritdoc />
    public async Task<Result<PushReadTagsDto>> GetReadTagsAsync(Guid deviceId, CancellationToken cancellationToken = default)
    {
        var userId = GetRequiredCurrentUser().Id!.Value;

        // 归属写进查询：别人的设备与不存在的设备答同一句 404，端点不是探针。
        var owned = await _devices.AsQueryable().AsNoTracking().AnyAsync(d => d.Id == deviceId && d.UserId == userId, cancellationToken);
        if (!owned)
            return Fail<PushReadTagsDto>("Device not found.", 404);

        var tags = await _deliveries.AsQueryable().AsNoTracking()
            .Where(x => x.DeviceId == deviceId && x.ReadAt != null)
            .OrderByDescending(x => x.ReadAt)
            .Take(PushDeliveryLimits.MaxReadTagsPerQuery)
            .Select(x => x.Tag)
            .ToListAsync(cancellationToken);

        return Ok(new PushReadTagsDto { Tags = tags });
    }

    /// <inheritdoc />
    /// <remarks>
    /// <para>
    /// ★ <b>先条件删除那一行，删到了才处理</b>：几个实例同时扫到同一行时只有一个删得到，于是不会发两遍。
    /// 要再推迟就插一行新的。代价是删除之后、发出之前进程退出会丢掉这一条（至多一次）。
    /// </para>
    /// <para>
    /// ★ <b>设备在推迟期间换了主人</b>（登出后另一个人登录，<c>UserId</c> 变了）时丢弃：推迟时它是 A 的设备，
    /// 到期时把 A 的通知发给 B 是泄露。设备没了或租约过期同样丢弃。
    /// </para>
    /// </remarks>
    public async Task<int> ProcessDueDeferralsAsync(CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;
        var due = await _deferrals.AsQueryable().AsNoTracking()
            .Where(d => d.DueAt <= now)
            .OrderBy(d => d.DueAt)
            .Take(DeferralBatchSize)
            .ToListAsync(cancellationToken);

        var processed = 0;
        foreach (var deferral in due)
        {
            var claimed = await _deferrals.AsQueryable().Where(d => d.Id == deferral.Id).ExecuteDeleteAsync(cancellationToken);
            if (claimed == 0)
                continue;

            processed++;
            await ProcessClaimedDeferralAsync(deferral, cancellationToken);
        }

        return processed;
    }

    private async Task ProcessClaimedDeferralAsync(PushDeferral deferral, CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        var device = await _devices.AsQueryable().AsNoTracking()
            .Where(d => d.Id == deferral.DeviceId)
            .Where(PushDeviceLease.ActiveAt(now, Options.LeaseDuration))
            .FirstOrDefaultAsync(cancellationToken);

        if (device == null || device.UserId != deferral.UserId)
        {
            Logger.LogInformation("Deferred push for tag {Tag} dropped: device {DeviceId} is gone, expired or changed hands.",
                deferral.Tag, deferral.DeviceId);
            return;
        }

        var attempt = deferral.Attempt + 1;
        var decision = await AskGateAsync(new PushGateContext(deferral.Tag, device.Id, device.UserId, device.Platform, deferral.RequestedAt, attempt), cancellationToken);
        if (decision.Verdict == PushGateVerdict.Skip)
            return;

        var request = new PushSendRequest
        {
            Tag = deferral.Tag,
            ProviderKey = deferral.ProviderKey,
            Content = new PushContent(deferral.Title, deferral.Body)
            {
                Link = deferral.Link,
                Data = deferral.DataJson == null ? null : JsonSerializer.Deserialize<Dictionary<string, string>>(deferral.DataJson),
            },
        };

        var dueAt = DueAtOf(decision, deferral.RequestedAt, now);
        if (dueAt != null)
        {
            await _deferrals.InsertAsync(NewDeferral(request, device, deferral.RequestedAt, dueAt.Value, attempt), cancellationToken);
            await _deferrals.SaveChangesAsync(cancellationToken);
            return;
        }

        if (decision.Verdict == PushGateVerdict.Defer)
        {
            Logger.LogInformation("Deferred push for tag {Tag} reached MaxDeferral while the gate still deferred it; sending to device {DeviceId}.",
                deferral.Tag, device.Id);
        }

        var sender = _providers.Resolve<IPushSender>(deferral.ProviderKey);
        if (sender == null)
        {
            Logger.LogError("Deferred push for tag {Tag} dropped: no push sender is registered for provider {ProviderKey}.",
                deferral.Tag, deferral.ProviderKey ?? NotificationProviderKeys.Default);
            return;
        }

        var outcome = await DeliverAsync(sender, device, request.Tag, request.Content, request.ProviderKey, cancellationToken);
        if (outcome.Status == PushDeviceSendStatus.Failed)
        {
            Logger.LogWarning("Deferred push for tag {Tag} to device {DeviceId} failed: {Reason}", deferral.Tag, device.Id, outcome.FailureReason);
        }
    }

    /// <inheritdoc />
    /// <remarks>
    /// 跨租户（<c>IgnoreQueryFilters</c>）一条语句删完：保留期与租约是部署级的，不随租户变，逐租户切换只会多跑几遍同样的条件。
    /// </remarks>
    public async Task<PushPurgeResult> PurgeAsync(CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;
        var options = Options;

        var deliveredBefore = now - options.DeliveryRetention;
        var deliveries = await _deliveries.AsQueryable().IgnoreQueryFilters()
            .Where(x => x.DeliveredAt < deliveredBefore)
            .ExecuteDeleteAsync(cancellationToken);

        var devices = await _devices.AsQueryable().IgnoreQueryFilters()
            .Where(PushDeviceLease.PurgeableAt(now, options.LeaseDuration, options.ExpiredDeviceRetention))
            .ExecuteDeleteAsync(cancellationToken);

        if (deliveries > 0 || devices > 0)
        {
            Logger.LogInformation("Push cleanup removed {Deliveries} delivery record(s) and {Devices} expired device(s).", deliveries, devices);
        }

        return new PushPurgeResult(deliveries, devices);
    }
}
