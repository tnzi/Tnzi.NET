
namespace Tnzi.Identity.Services;

/// <summary>
/// 基于 Redis 分布式缓存的会话管理服务实现
/// 适用于高并发、分布式部署场景
/// </summary>
public class DistributedSessionService : ApplicationService, ISessionService
{
    private readonly IDistributedCache _cache;
    private readonly SessionOptions _sessionOptions;
    // Scoped 服务：IOptionsSnapshot 每请求重算，AccountSecurity.SessionTimeoutMinutes 随请求热更新。
    private readonly IOptionsSnapshot<IdentityOptions>? _identityOptions;
    private readonly IRepository<UserSession, Guid>? _repository;
    private readonly IUserTenantScopeProvider _scope;
    private readonly IDistributedLock? _distributedLock;
    private readonly IEventBus? _eventBus;

    /// <summary>
    /// 活动时间的最小写入间隔（秒）。与 <see cref="DatabaseSessionService"/> 同口径：
    /// 闲置超时的量级是分钟，一分钟的写入粒度对它没有影响，而每请求一次写是不可接受的。
    /// </summary>
    private const int ActivityWriteThrottleSeconds = 60;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false
    };

    // 锁超时时间
    private static readonly TimeSpan LockTimeout = TimeSpan.FromSeconds(5);
    /// <summary>用户会话索引滑动过期时长的下限（天）。实际取它与「刷新令牌周期 + 1 天」里更长的那个。</summary>
    private const int MinUserSessionsIndexDays = 30;

    /// <summary>
    /// 撤销标记的存活时间。它只需要比任何一个「撤销之前读、撤销之后写」的在途请求活得久
    /// （见 <see cref="RepairIfRevokedAsync"/>）；会话本身的已撤销状态在会话那条记录里。
    /// </summary>
    private static readonly TimeSpan RevocationMarkerLifetime = TimeSpan.FromHours(1);

    /// <summary>
    /// 初始化一个 <see cref="DistributedSessionService"/>。<c>scope</c>（当前请求能碰到哪些用户）
    /// 的口径与 <see cref="DatabaseSessionService"/> 相同，必填的理由也相同。
    /// </summary>
    public DistributedSessionService(
        IDistributedCache cache,
        IOptions<SessionOptions> sessionOptions,
        IServiceProvider serviceProvider,
        IUserTenantScopeProvider scope,
        IRepository<UserSession, Guid>? repository = null,
        IDistributedLock? distributedLock = null,
        IOptionsSnapshot<IdentityOptions>? identityOptions = null,
        IEventBus? eventBus = null)
        : base(serviceProvider)
    {
        _cache = Check.NotNull(cache);
        _sessionOptions = Check.NotNull(sessionOptions).Value;
        _scope = Check.NotNull(scope);
        _identityOptions = identityOptions;
        _repository = repository;
        _distributedLock = distributedLock;
        _eventBus = eventBus;

        // 验证：如果启用了数据库审计日志，必须有 repository
        if (_sessionOptions.KeepDatabaseAuditLog && _repository == null)
        {
            throw new InvalidOperationException(
                "Session.KeepDatabaseAuditLog is enabled but IRepository<UserSession, Guid> is not available. " +
                "Please ensure the Identity module's DbContext is properly configured, or disable KeepDatabaseAuditLog.");
        }
    }

    /// <inheritdoc />
    public Task<Guid> CreateSessionAsync(
        Guid userId, string? deviceInfo, string? ipAddress, string? userAgent, DateTime? expiresAt = null, SessionAbsoluteLifetime? absoluteLifetime = null)
        => CreateSessionCoreAsync(userId, deviceInfo, ipAddress, userAgent, expiresAt, delegation: null, absoluteLifetime);

    /// <inheritdoc />
    public Task<Guid> CreateDelegatedSessionAsync(DelegatedSessionCreation creation)
    {
        Check.NotNull(creation);
        return CreateSessionCoreAsync(
            creation.UserId, creation.DeviceInfo, creation.IpAddress, creation.UserAgent, creation.ExpiresAt, creation.Delegation, absoluteLifetime: null);
    }

    /// <inheritdoc />
    public async Task<DelegatedSessionInfo?> GetDelegationAsync(Guid sessionId)
    {
        if (sessionId == Guid.Empty)
        {
            return null;
        }

        var sessionData = await GetSessionDataAsync(sessionId);
        if (sessionData?.GroupKey == null)
        {
            return null;
        }

        // 与数据库实现同口径：委派会话恒有绝对到期时间，读到 null 按已到期处理。
        return new DelegatedSessionInfo(
            sessionData.GroupKey,
            sessionData.Label,
            sessionData.Claims ?? new Dictionary<string, string>(),
            sessionData.AbsoluteExpiresAt ?? DateTime.MinValue);
    }

    private async Task<Guid> CreateSessionCoreAsync(
        Guid userId, string? deviceInfo, string? ipAddress, string? userAgent, DateTime? expiresAt, DelegatedSessionInfo? delegation,
        SessionAbsoluteLifetime? absoluteLifetime)
    {
        var sessionId = Guid.NewGuid();
        var now = DateTime.UtcNow;
        // 绝对上限在建立那一刻定死，任何续期都不会推动它（与数据库实现同口径）。签发方按次指定了上限就用它，否则按部署配置。
        // 委派会话另有请求方给的到期时间，取两者里更早的那个（委派会话不接受按次指定）。
        var absoluteExpiresAt = SessionLifetime.ComputeAbsoluteExpiry(now, _sessionOptions.AbsoluteLifetimeHours, absoluteLifetime);
        if (delegation != null)
        {
            absoluteExpiresAt = SessionLifetime.ClampToAbsolute(delegation.AbsoluteExpiresAt, absoluteExpiresAt);
        }

        var effectiveExpiresAt = expiresAt.HasValue
            ? SessionLifetime.ClampToAbsolute(expiresAt.Value, absoluteExpiresAt)
            : absoluteExpiresAt;

        var sessionData = new SessionData
        {
            Id = sessionId,
            UserId = userId,
            DeviceInfo = deviceInfo,
            IpAddress = ipAddress,
            UserAgent = userAgent,
            CreationTime = now,
            LastActivityTime = now,
            ExpiresAt = effectiveExpiresAt,
            AbsoluteExpiresAt = absoluteExpiresAt,
            GroupKey = delegation?.GroupKey,
            Label = delegation?.Label,
            Claims = delegation == null ? null : new Dictionary<string, string>(delegation.Claims),
            IsRevoked = false
        };

        // 存储到 Redis
        await SetSessionAsync(sessionData);

        // 添加到用户会话索引
        await AddToUserSessionsIndexAsync(userId, sessionId);

        // 如果启用了数据库审计日志，同时写入数据库
        if (_sessionOptions.KeepDatabaseAuditLog && _repository != null)
        {
            var session = new UserSession
            {
                Id = sessionId,
                UserId = userId,
                DeviceInfo = deviceInfo,
                IpAddress = ipAddress,
                UserAgent = userAgent,
                CreationTime = now,
                LastActivityTime = now,
                ExpiresAt = effectiveExpiresAt,
                AbsoluteExpiresAt = absoluteExpiresAt,
                GroupKey = delegation?.GroupKey,
                Label = delegation?.Label,
                ClaimsJson = delegation == null ? null : DelegatedSessionRules.SerializeClaims(delegation.Claims),
                IsRevoked = false
            };
            await _repository.InsertAsync(session);
        }

        LogInformation("Session created: {SessionId} for user: {UserId}", sessionId, userId);
        return sessionId;
    }

    /// <inheritdoc />
    public async Task<bool> IsSessionValidAsync(Guid sessionId)
    {
        if (sessionId == Guid.Empty)
        {
            return false;
        }

        // Redis 记录本身即缓存：TTL 过期返回 null，撤销则 IsRevoked=true。
        var sessionData = await GetSessionDataAsync(sessionId);
        return sessionData != null && IsAlive(sessionData, DateTime.UtcNow);
    }

    /// <summary>
    /// <see cref="SessionData"/> → DTO。两处列表构造与 <see cref="GetSessionAsync"/> 共用，
    /// 避免再出现「某一处漏填 ExpiresAt，于是那条路径上所有会话都被当成永不过期」那类偏差。
    /// </summary>
    private static UserSessionDto ToDto(SessionData sessionData) => new()
    {
        Id = sessionData.Id,
        UserId = sessionData.UserId,
        DeviceInfo = sessionData.DeviceInfo,
        IpAddress = sessionData.IpAddress,
        UserAgent = sessionData.UserAgent,
        CreationTime = sessionData.CreationTime,
        LastActivityTime = sessionData.LastActivityTime,
        // 必须带上硬过期时间：调用方（LoginSessionCoordinator）据 ExpiresAt
        // 判定会话是否仍计入并发数，漏填会让 Redis 模式下所有会话被视为"永不过期"。
        ExpiresAt = sessionData.ExpiresAt,
        AbsoluteExpiresAt = sessionData.AbsoluteExpiresAt,
        GroupKey = sessionData.GroupKey,
        Label = sessionData.Label,
        IsRevoked = sessionData.IsRevoked,
        RevokedAt = sessionData.RevokedAt
    };

    /// <inheritdoc />
    public async Task<Result<IEnumerable<UserSessionDto>>> GetUserSessionsAsync(Guid userId, bool includeRevoked = false)
    {
        if (!await _scope.ContainsAsync(userId))
        {
            return Fail<IEnumerable<UserSessionDto>>("User not found", 404, ErrorCodes.IDENTITY_USER_NOT_FOUND);
        }

        var sessionIds = await GetUserSessionsIndexAsync(userId);
        if (!sessionIds.Any())
        {
            return Ok<IEnumerable<UserSessionDto>>(Enumerable.Empty<UserSessionDto>());
        }

        // 并行获取所有会话数据，减少总耗时
        var sessionDataTasks = sessionIds.Select(sessionId => GetSessionDataAsync(sessionId));
        var sessionDataResults = await Task.WhenAll(sessionDataTasks);

        var sessions = new List<UserSessionDto>();
        var expiredSessionIds = new List<Guid>();

        for (int i = 0; i < sessionIds.Count; i++)
        {
            var sessionData = sessionDataResults[i];
            if (sessionData == null)
            {
                // 会话已过期，记录待移除
                expiredSessionIds.Add(sessionIds[i]);
                continue;
            }

            if (!includeRevoked && sessionData.IsRevoked)
            {
                continue;
            }

            sessions.Add(ToDto(sessionData));
        }

        // 批量移除过期的会话索引（后台执行，不阻塞返回）
        // 使用 Task 执行后台清理，避免阻塞主流程
        // 注意：即使清理失败，过期会话也会在下次查询时自动清理，影响有限
        if (expiredSessionIds.Any())
        {
            _ = CleanupExpiredSessionsAsync(userId, expiredSessionIds);
        }

        return Ok<IEnumerable<UserSessionDto>>(sessions.OrderByDescending(s => s.LastActivityTime));
    }

    /// <inheritdoc />
    public async Task<Result<IPagedList<UserSessionDto>>> GetSessionsAsync(SessionQueryDto query)
    {
        Check.NotNull(query);

        // Redis 无法高效遍历全部会话 - 与 GetSessionStatisticsAsync 同理，
        // 启用数据库审计日志时降级到数据库查询。
        if (_sessionOptions.KeepDatabaseAuditLog && _repository != null)
        {
            var queryable = WhereInScope(_repository.AsQueryable())
                .WhereIf(us => us.UserId == query.UserId!.Value, query.UserId.HasValue)
                .WhereIf(us => !us.IsRevoked, !query.IncludeRevoked)
                .OrderByDescending(us => us.LastActivityTime)
                .ThenByDescending(us => us.CreationTime);

            var totalCount = await queryable.CountAsync();
            var sessions = await queryable
                .Skip((query.PageIndex - 1) * query.PageSize)
                .Take(query.PageSize)
                .ProjectTo<UserSession, UserSessionDto>()
                .ToListAsync();

            if (sessions.Count > 0)
            {
                var userIds = sessions.Select(s => s.UserId).Distinct().ToList();
                var userRepository = ServiceProvider?.GetService<IRepository<User, Guid>>();
                if (userRepository != null)
                {
                    var users = await userRepository
                        .Where(u => userIds.Contains(u.Id))
                        .Select(u => new { u.Id, u.UserName })
                        .ToListAsync();
                    var nameMap = users.ToDictionary(u => u.Id, u => u.UserName);
                    foreach (var session in sessions)
                    {
                        session.UserName = nameMap.GetValueOrDefault(session.UserId);
                    }
                }
            }

            var paged = new PagedList<UserSessionDto>(sessions, query.PageIndex, query.PageSize, totalCount);
            return Ok<IPagedList<UserSessionDto>>(paged);
        }

        LogWarning("Global session listing is not available in Redis mode without KeepDatabaseAuditLog enabled.");
        return Ok<IPagedList<UserSessionDto>>(new PagedList<UserSessionDto>(new List<UserSessionDto>(), query.PageIndex, query.PageSize, 0));
    }

    /// <inheritdoc />
    public async Task<Result> RevokeSessionAsync(Guid sessionId)
    {
        var sessionData = await GetScopedSessionDataAsync(sessionId);
        if (sessionData == null)
        {
            return Fail("Session not found", 404, ErrorCodes.RESOURCE_NOT_FOUND);
        }

        if (sessionData.IsRevoked)
        {
            return Fail("Session already revoked", 400, ErrorCodes.VALIDATION_ERROR);
        }

        await RevokeSessionDataAsync(sessionData, DateTime.UtcNow);

        // 从用户会话索引中移除
        await RemoveFromUserSessionsIndexAsync(sessionData.UserId, sessionId);

        // 如果启用了数据库审计日志，同时更新数据库
        if (_sessionOptions.KeepDatabaseAuditLog && _repository != null)
        {
            var dbSession = await _repository.GetAsync(sessionId);
            if (dbSession != null)
            {
                dbSession.IsRevoked = true;
                dbSession.RevokedAt = sessionData.RevokedAt;
                await _repository.UpdateAsync(dbSession);
            }
        }

        LogInformation("Session revoked: {SessionId}", sessionId);
        return Ok();
    }

    /// <inheritdoc />
    public async Task<Result> RevokeAllSessionsAsync(Guid userId, Guid? excludeSessionId = null)
    {
        if (!await _scope.ContainsAsync(userId))
        {
            return Fail("User not found", 404, ErrorCodes.IDENTITY_USER_NOT_FOUND);
        }

        var sessionIds = await GetUserSessionsIndexAsync(userId);

        // 过滤掉要排除的会话ID
        var sessionsToRevoke = excludeSessionId.HasValue
            ? sessionIds.Where(id => id != excludeSessionId.Value).ToList()
            : sessionIds.ToList();

        if (!sessionsToRevoke.Any())
        {
            return Ok();
        }

        // 并行获取所有会话数据，提升性能
        var sessionDataTasks = sessionsToRevoke.Select(sessionId => GetSessionDataAsync(sessionId));
        var sessionDataResults = await Task.WhenAll(sessionDataTasks);

        // 批量更新Redis中的会话状态（并行执行；每一条内部先写撤销标记再写会话，见 RevokeSessionDataAsync）
        var revokedAt = DateTime.UtcNow;
        var updateTasks = sessionDataResults
            .Where(sessionData => sessionData != null && !sessionData.IsRevoked)
            .Select(sessionData => RevokeSessionDataAsync(sessionData!, revokedAt));
        await Task.WhenAll(updateTasks);

        // 从用户会话索引中移除（由于分布式锁，需要逐个处理，但可以并行尝试）
        // 注意：RemoveFromUserSessionsIndexAsync内部有锁保护，可以安全地并行调用
        var removeTasks = sessionsToRevoke.Select(sessionId => RemoveFromUserSessionsIndexAsync(userId, sessionId));
        await Task.WhenAll(removeTasks);

        // 如果启用了数据库审计日志，同时更新数据库
        if (_sessionOptions.KeepDatabaseAuditLog && _repository != null)
        {
            var dbSessions = await _repository.Where(us => us.UserId == userId && !us.IsRevoked)
                .ToListAsync();

            var sessionsToUpdate = excludeSessionId.HasValue
                ? dbSessions.Where(s => s.Id != excludeSessionId.Value).ToList()
                : dbSessions.ToList();

            foreach (var dbSession in sessionsToUpdate)
            {
                dbSession.IsRevoked = true;
                dbSession.RevokedAt = DateTime.UtcNow;
            }

            if (sessionsToUpdate.Any())
            {
                await _repository.UpdateManyAsync(sessionsToUpdate);
            }
        }

        LogInformation("All sessions revoked for user: {UserId} (excluding: {ExcludeSessionId})", userId, excludeSessionId?.ToString() ?? string.Empty);
        return Ok();
    }

    /// <inheritdoc />
    public async Task<Result> UpdateActivityTimeAsync(Guid sessionId)
    {
        var sessionData = await GetScopedSessionDataAsync(sessionId);
        if (sessionData == null)
        {
            return Fail("Session not found", 404, ErrorCodes.RESOURCE_NOT_FOUND);
        }

        if (sessionData.IsRevoked)
        {
            return Fail("Session is revoked", 400, ErrorCodes.VALIDATION_ERROR);
        }

        sessionData.LastActivityTime = DateTime.UtcNow;
        await SetSessionAsync(sessionData);
        if (await RepairIfRevokedAsync(sessionData))
        {
            return Fail("Session is revoked", 400, ErrorCodes.VALIDATION_ERROR);
        }

        return Ok();
    }

    /// <inheritdoc />
    public async Task<Result> RenewSessionAsync(Guid sessionId, DateTime expiresAt)
    {
        var sessionData = await GetSessionDataAsync(sessionId);
        if (sessionData == null || sessionData.IsRevoked)
        {
            return Ok();
        }

        sessionData.LastActivityTime = DateTime.UtcNow;
        // ★ 续期不得越过绝对上限，否则滑动窗口可以被无限往后推（与数据库实现同口径）。
        sessionData.ExpiresAt = SessionLifetime.ClampToAbsolute(expiresAt, sessionData.AbsoluteExpiresAt);
        // SetSessionAsync 会据 ExpiresAt 重设 Redis 绝对 TTL（滑动延长记录存活）。
        await SetSessionAsync(sessionData);
        if (await RepairIfRevokedAsync(sessionData))
        {
            return Ok();
        }

        // ★ 用户会话索引有自己的过期时间。不在这里续上，一条靠刷新活得比索引久的会话
        //   （按次指定不设上限或更长上限的设备会话、全局上限为 0 的部署）就从用户的会话列表里消失，
        //   「撤销该用户全部会话」（改密码、停用账号）也撤不到它 —— 会话本身却照样有效。
        await RenewUserSessionsIndexAsync(sessionData.UserId, sessionId);

        // 若启用数据库审计日志，同步更新。只写两列、只在行未撤销时写：整行写回会把并发的撤销抹掉
        // （与 DatabaseSessionService.RenewSessionAsync 同一理由）。
        if (_sessionOptions.KeepDatabaseAuditLog && _repository != null)
        {
            var renewedActivity = sessionData.LastActivityTime;
            var renewedExpiry = sessionData.ExpiresAt;
            await _repository
                .Where(s => s.Id == sessionId && !s.IsRevoked)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(s => s.LastActivityTime, renewedActivity)
                    .SetProperty(s => s.ExpiresAt, renewedExpiry));
        }

        return Ok();
    }

    /// <inheritdoc />
    public async Task<Result<int>> CleanExpiredSessionsAsync(TimeSpan inactiveThreshold)
    {
        var result = await CleanInactiveSessionsAsync(inactiveThreshold);
        return result.Succeeded ? Ok(result.Data!.Count) : Fail<int>(result.Message ?? "Cleanup failed", result.Code ?? 500);
    }

    /// <inheritdoc />
    /// <remarks>裁剪口径与 <see cref="DatabaseSessionService.CleanInactiveSessionsAsync"/> 相同：整表扫不经任何 id，范围只能在这里加。</remarks>
    public async Task<Result<IReadOnlyCollection<Guid>>> CleanInactiveSessionsAsync(TimeSpan inactiveThreshold)
    {
        // Redis 会话使用 TTL 自动过期，无法高效遍历所有会话
        // 如果启用了数据库审计日志，清理数据库中的过期记录
        if (_sessionOptions.KeepDatabaseAuditLog && _repository != null)
        {
            var cutoffTime = DateTime.UtcNow - inactiveThreshold;

            var expiredSessions = await WhereInScope(_repository.Where(us => !us.IsRevoked && us.LastActivityTime < cutoffTime))
                .ToListAsync();

            if (expiredSessions.Count == 0)
            {
                return Ok<IReadOnlyCollection<Guid>>(Array.Empty<Guid>());
            }

            foreach (var session in expiredSessions)
            {
                session.IsRevoked = true;
                session.RevokedAt = DateTime.UtcNow;
            }

            var ids = expiredSessions.Select(s => s.Id).ToArray();
            await _repository.UpdateManyAsync(expiredSessions);

            LogInformation("Cleaned {Count} expired sessions from database (inactive since {CutoffTime})", ids.Length, cutoffTime);
            return Ok<IReadOnlyCollection<Guid>>(ids);
        }

        // Redis 模式下没有数据库审计日志，会话由 Redis TTL 自动清理
        LogInformation("Redis sessions are automatically cleaned by TTL expiration. No manual cleanup needed.");
        return Ok<IReadOnlyCollection<Guid>>(Array.Empty<Guid>());
    }

    /// <inheritdoc />
    public async Task<Result<SessionStatisticsDto>> GetSessionStatisticsAsync()
    {
        // Redis 无法高效遍历所有会话，降级到数据库查询
        if (_sessionOptions.KeepDatabaseAuditLog && _repository != null)
        {
            var activeSessions = WhereInScope(_repository.Where(us => !us.IsRevoked));

            var activeSessionCount = await activeSessions.CountAsync();
            var onlineUserCount = await activeSessions.Select(us => us.UserId).Distinct().CountAsync();

            var topDevices = await activeSessions
                .Where(us => us.DeviceInfo != null && us.DeviceInfo != string.Empty)
                .GroupBy(us => us.DeviceInfo!)
                .Select(g => new DeviceStatItem
                {
                    DeviceInfo = g.Key,
                    Count = g.Count()
                })
                .OrderByDescending(d => d.Count)
                .Take(5)
                .ToListAsync();

            return Ok(new SessionStatisticsDto
            {
                ActiveSessionCount = activeSessionCount,
                OnlineUserCount = onlineUserCount,
                TopDevices = topDevices
            });
        }

        // 没有数据库审计日志时，无法提供统计
        LogWarning("Session statistics are not available in Redis mode without KeepDatabaseAuditLog enabled.");
        return Ok(new SessionStatisticsDto());
    }

    /// <inheritdoc />
    public async Task<Result<IEnumerable<ActiveUserSummaryDto>>> GetActiveUsersAsync(int top = 50)
    {
        if (top <= 0) top = 50;
        if (top > 500) top = 500;

        // Same rationale as GetSessionStatisticsAsync - Redis can't aggregate
        // efficiently, so we fall back to the DB audit log when present.
        if (_sessionOptions.KeepDatabaseAuditLog && _repository != null)
        {
            var aggregates = await WhereInScope(_repository.Where(us => !us.IsRevoked))
                .GroupBy(us => us.UserId)
                .Select(g => new
                {
                    UserId = g.Key,
                    SessionCount = g.Count(),
                    LastActivityTime = g.Max(us => us.LastActivityTime),
                })
                .OrderByDescending(x => x.LastActivityTime)
                .Take(top)
                .ToListAsync();

            if (aggregates.Count == 0)
            {
                return Ok<IEnumerable<ActiveUserSummaryDto>>(Array.Empty<ActiveUserSummaryDto>());
            }

            var userIds = aggregates.Select(a => a.UserId).ToList();
            var userRepository = ServiceProvider?.GetService<IRepository<User, Guid>>();
            Dictionary<Guid, string?> nameMap;
            if (userRepository != null)
            {
                var users = await userRepository
                    .Where(u => userIds.Contains(u.Id))
                    .Select(u => new { u.Id, u.UserName })
                    .ToListAsync();
                nameMap = users.ToDictionary(u => u.Id, u => u.UserName);
            }
            else
            {
                nameMap = new Dictionary<Guid, string?>();
            }

            var result = aggregates
                .Select(a => new ActiveUserSummaryDto
                {
                    UserId = a.UserId,
                    UserName = nameMap.GetValueOrDefault(a.UserId),
                    SessionCount = a.SessionCount,
                    LastActivityTime = a.LastActivityTime,
                })
                .ToList();

            return Ok<IEnumerable<ActiveUserSummaryDto>>(result);
        }

        LogWarning("Active user list is not available in Redis mode without KeepDatabaseAuditLog enabled.");
        return Ok<IEnumerable<ActiveUserSummaryDto>>(Array.Empty<ActiveUserSummaryDto>());
    }

    /// <summary>
    /// 把「当前租户范围」加到数据库审计表的查询上（全局列表 / 统计 / 活跃用户都降级到它）。
    /// </summary>
    private IQueryable<UserSession> WhereInScope(IQueryable<UserSession> query)
    {
        var ids = _scope.InScopeUserIds();
        return ids == null ? query : query.Where(us => ids.Contains(us.UserId));
    }

    /// <summary>
    /// 按 id 取会话数据，且只取其主人在范围内的：不在范围内与不存在同样返回 <c>null</c>。
    /// </summary>
    private async Task<SessionData?> GetScopedSessionDataAsync(Guid sessionId)
    {
        var sessionData = await GetSessionDataAsync(sessionId);
        if (sessionData == null)
        {
            return null;
        }

        return await _scope.ContainsAsync(sessionData.UserId) ? sessionData : null;
    }

    #region Redis 操作辅助方法

    private string GetSessionKey(Guid sessionId) => $"{_sessionOptions.RedisKeyPrefix}:{sessionId}";
    private string GetRevokedMarkerKey(Guid sessionId) => $"{_sessionOptions.RedisKeyPrefix}:Revoked:{sessionId}";
    private string GetUserSessionsIndexKey(Guid userId) => $"{_sessionOptions.RedisKeyPrefix}:User:{userId}";

    /// <summary>
    /// 撤销一条会话记录：<b>先写撤销标记，再写会话</b>。
    /// </summary>
    /// <remarks>
    /// ★★★ 会话在缓存里是一整条 JSON，活动续期、刷新续期、撤销都是「读出来、改一处、整条写回」。
    /// 续期那一方若在撤销之前读、在撤销之后写，写回的就是一份 <c>IsRevoked = false</c> 的旧快照：
    /// 撤销答了成功、用户索引里也删掉了这条会话（之后的「登出所有设备」都看不见它），
    /// 手里攥着 access token 的一方却每次请求都还过得了校验。分布式缓存没有比较并交换，
    /// 于是撤销另写一个标记，续期在写回<b>之后</b>查它（<see cref="RepairIfRevokedAsync"/>）：
    /// 查不到，说明那次查在标记写下之前，于是续期的写回也在撤销的写回之前，撤销的那次写回在后、留得下来；
    /// 查得到，续期自己把会话改回已撤销。两种交错都以「已撤销」收场。
    /// </remarks>
    private async Task RevokeSessionDataAsync(SessionData sessionData, DateTime revokedAt)
    {
        await _cache.SetStringAsync(
            GetRevokedMarkerKey(sessionData.Id),
            revokedAt.ToString("O", CultureInfo.InvariantCulture),
            new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = RevocationMarkerLifetime });

        sessionData.IsRevoked = true;
        sessionData.RevokedAt = revokedAt;
        await SetSessionAsync(sessionData);
    }

    /// <summary>
    /// 续期写回之后调用：会话在这次读与写之间被撤销了，就把它改回已撤销。返回是否被撤销。
    /// </summary>
    private async Task<bool> RepairIfRevokedAsync(SessionData sessionData)
    {
        var marker = await _cache.GetStringAsync(GetRevokedMarkerKey(sessionData.Id));
        if (string.IsNullOrEmpty(marker))
        {
            return false;
        }

        sessionData.IsRevoked = true;
        sessionData.RevokedAt = DateTime.TryParse(marker, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var revokedAt)
            ? revokedAt
            : DateTime.UtcNow;
        await SetSessionAsync(sessionData);

        LogWarning("Session {SessionId} was revoked while a request was renewing it; the revocation has been restored.", sessionData.Id);
        return true;
    }

    private async Task<SessionData?> GetSessionDataAsync(Guid sessionId)
    {
        var key = GetSessionKey(sessionId);
        var json = await _cache.GetStringAsync(key);
        if (string.IsNullOrEmpty(json))
        {
            return null;
        }

        return JsonSerializer.Deserialize<SessionData>(json, JsonOptions);
    }

    private async Task SetSessionAsync(SessionData sessionData)
    {
        var key = GetSessionKey(sessionData.Id);
        var json = JsonSerializer.Serialize(sessionData, JsonOptions);

        var options = new DistributedCacheEntryOptions();

        // 会话硬过期（绑定刷新令牌生命周期）优先：显式 ExpiresAt 时用绝对 TTL，
        // 使登录会话记录活到刷新令牌到期，避免因短会话超时把刷新令牌"提前作废"。
        if (sessionData.ExpiresAt.HasValue)
        {
            var ttl = sessionData.ExpiresAt.Value - DateTime.UtcNow;
            // 已过期则给一个极短 TTL 让其尽快消失（GetSession/IsSessionValid 也会判定失效）。
            options.AbsoluteExpirationRelativeToNow = ttl > TimeSpan.Zero ? ttl : TimeSpan.FromSeconds(1);
        }
        else
        {
            // 无显式过期（遗留语义）：沿用 ExpirationMinutes / AccountSecurity.SessionTimeoutMinutes。
            var expirationMinutes = _sessionOptions.ExpirationMinutes;
            if (expirationMinutes == 0)
            {
                var accountSecurityTimeout = _identityOptions?.Value?.AccountSecurity?.SessionTimeoutMinutes ?? 0;
                if (accountSecurityTimeout > 0)
                {
                    expirationMinutes = accountSecurityTimeout;
                }
                // 如果仍然为 0，则不设置过期时间（永不过期）
            }

            if (expirationMinutes > 0)
            {
                if (_sessionOptions.SlidingExpiration)
                {
                    options.SlidingExpiration = TimeSpan.FromMinutes(expirationMinutes);
                }
                else
                {
                    options.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(expirationMinutes);
                }
            }
        }

        await _cache.SetStringAsync(key, json, options);
    }

    private async Task<List<Guid>> GetUserSessionsIndexAsync(Guid userId)
    {
        var key = GetUserSessionsIndexKey(userId);
        var json = await _cache.GetStringAsync(key);
        if (string.IsNullOrEmpty(json))
        {
            return new List<Guid>();
        }

        return JsonSerializer.Deserialize<List<Guid>>(json, JsonOptions) ?? new List<Guid>();
    }

    /// <summary>
    /// 用户会话索引的滑动过期时长：30 天与「刷新令牌周期 + 1 天」里更长的那个。
    /// </summary>
    /// <remarks>
    /// ★ 索引必须活得比它列出的任何一条还能被刷新救回来的会话久。一条会话离线不刷新，最多还能活一个刷新令牌周期
    /// （会话记录的 TTL 跟着 <c>ExpiresAt</c> 走，而 <c>ExpiresAt</c> 是上一次刷新时的「现在 + 刷新周期」）；
    /// 索引若先过期，这条会话在那段时间里不在用户的会话列表里，<see cref="RevokeAllSessionsAsync"/>
    /// （改密、停用账号、登出其它设备）也撤不到它。刷新周期没有上限，所以索引的时长跟着它走，而不是一个固定的 30 天。
    /// </remarks>
    private TimeSpan UserSessionsIndexLifetime
    {
        get
        {
            var refreshDays = _identityOptions?.Value?.Jwt?.RefreshTokenExpirationDays ?? 0;
            return TimeSpan.FromDays(Math.Max(MinUserSessionsIndexDays, refreshDays + 1));
        }
    }

    private async Task SetUserSessionsIndexAsync(Guid userId, List<Guid> sessionIds)
    {
        var key = GetUserSessionsIndexKey(userId);
        var json = JsonSerializer.Serialize(sessionIds, JsonOptions);

        // 滑动过期：续期（RenewSessionAsync）只需 RefreshAsync 推后它，不必读改写整份索引。
        var options = new DistributedCacheEntryOptions
        {
            SlidingExpiration = UserSessionsIndexLifetime
        };

        await _cache.SetStringAsync(key, json, options);
    }

    /// <summary>
    /// 续期一条会话时顺带续上用户会话索引：会话已在索引里就只推后索引的滑动过期（<c>RefreshAsync</c>，不写值）；
    /// 不在（索引已过期、或升级前写下的旧索引到期了）就把它加回去。
    /// </summary>
    /// <remarks>
    /// ★ 刻意不读改写整份索引：没有分布式锁时，读改写会把同一时刻并发登录刚加进索引的会话覆盖掉，
    /// 而续期在每次刷新上都会发生。<c>RefreshAsync</c> 不碰值，没有这个竞争，也不用取锁。
    /// </remarks>
    private async Task RenewUserSessionsIndexAsync(Guid userId, Guid sessionId)
    {
        var sessionIds = await GetUserSessionsIndexAsync(userId);
        if (sessionIds.Contains(sessionId))
        {
            await _cache.RefreshAsync(GetUserSessionsIndexKey(userId));
            return;
        }

        await AddToUserSessionsIndexAsync(userId, sessionId);
    }

    private async Task AddToUserSessionsIndexAsync(Guid userId, Guid sessionId)
    {
        var lockKey = $"{_sessionOptions.RedisKeyPrefix}:Lock:User:{userId}";

        // 如果有分布式锁，使用锁保护并发操作
        if (_distributedLock != null)
        {
            await using var handle = await _distributedLock.AcquireAsync(lockKey, LockTimeout);
            if (handle != null)
            {
                await AddToIndexWithoutLockAsync(userId, sessionId);
            }
            else
            {
                // 获取锁失败，不执行无锁操作以避免数据不一致
                // 记录错误，会话索引可能不完整，但会话数据本身已保存，影响有限
                LogWarning("Failed to acquire lock for user session index: {UserId}. Session index update skipped to avoid race condition.", userId);
            }
        }
        else
        {
            // 无分布式锁时直接操作（可能存在竞态条件，但影响有限）
            // 注意：在高并发场景下，建议配置分布式锁服务
            await AddToIndexWithoutLockAsync(userId, sessionId);
        }
    }

    private async Task AddToIndexWithoutLockAsync(Guid userId, Guid sessionId)
    {
        var sessionIds = await GetUserSessionsIndexAsync(userId);
        if (!sessionIds.Contains(sessionId))
        {
            sessionIds.Add(sessionId);
            await SetUserSessionsIndexAsync(userId, sessionIds);
        }
    }

    private async Task RemoveFromUserSessionsIndexAsync(Guid userId, Guid sessionId)
    {
        var lockKey = $"{_sessionOptions.RedisKeyPrefix}:Lock:User:{userId}";

        // 如果有分布式锁，使用锁保护并发操作
        if (_distributedLock != null)
        {
            await using var handle = await _distributedLock.AcquireAsync(lockKey, LockTimeout);
            if (handle != null)
            {
                await RemoveFromIndexWithoutLockAsync(userId, sessionId);
            }
            else
            {
                // 获取锁失败，不执行无锁操作以避免数据不一致
                // 记录警告，索引可能包含已撤销的会话，但会在后续查询时自动清理
                LogWarning("Failed to acquire lock for user session index removal: {UserId}. Index update skipped to avoid race condition.", userId);
            }
        }
        else
        {
            // 无分布式锁时直接操作
            // 注意：在高并发场景下，建议配置分布式锁服务
            await RemoveFromIndexWithoutLockAsync(userId, sessionId);
        }
    }

    private async Task RemoveFromIndexWithoutLockAsync(Guid userId, Guid sessionId)
    {
        var sessionIds = await GetUserSessionsIndexAsync(userId);
        if (sessionIds.Remove(sessionId))
        {
            await SetUserSessionsIndexAsync(userId, sessionIds);
        }
    }

    /// <summary>
    /// 后台清理过期的会话索引
    /// </summary>
    private async Task CleanupExpiredSessionsAsync(Guid userId, List<Guid> expiredSessionIds)
    {
        var failedCount = 0;
        foreach (var expiredSessionId in expiredSessionIds)
        {
            try
            {
                await RemoveFromUserSessionsIndexAsync(userId, expiredSessionId);
            }
            catch (Exception ex)
            {
                failedCount++;
                Logger.LogWarning(ex, "Failed to remove expired session {SessionId} from index for user {UserId}", expiredSessionId, userId);
                // 如果失败次数过多，停止处理以避免日志洪水
                if (failedCount > expiredSessionIds.Count / 2)
                {
                    LogWarning("Too many failures when removing expired sessions, stopping cleanup for user {UserId}", userId);
                    break;
                }
            }
        }

        if (failedCount > 0 && failedCount < expiredSessionIds.Count)
        {
            LogInformation("Removed {SuccessCount} expired sessions from index for user {UserId}, {FailedCount} failed",
                expiredSessionIds.Count - failedCount, userId, failedCount);
        }
    }

    #endregion

    /// <summary>
    /// 会话数据（Redis存储用）
    /// </summary>
    private class SessionData
    {
        public Guid Id { get; set; }
        public Guid UserId { get; set; }
        public string? DeviceInfo { get; set; }
        public string? IpAddress { get; set; }
        public string? UserAgent { get; set; }
        public DateTime CreationTime { get; set; }
        public DateTime LastActivityTime { get; set; }
        public DateTime? ExpiresAt { get; set; }

        /// <summary>会话绝对过期时间（建立时定死，续期不推动）。null = 不设上限。</summary>
        public DateTime? AbsoluteExpiresAt { get; set; }

        /// <summary>委派会话的分组键；非 null 即委派会话。</summary>
        public string? GroupKey { get; set; }

        /// <summary>委派会话的显示名。</summary>
        public string? Label { get; set; }

        /// <summary>委派会话的应用声明（字典的键不受命名策略影响，原样往返）。</summary>
        public Dictionary<string, string>? Claims { get; set; }

        public bool IsRevoked { get; set; }
        public DateTime? RevokedAt { get; set; }
    }

    // ------------------------------------------------------------------------
    // 每请求校验：设备特征比对、来源地址处理、活动时间续期。
    //
    // ★ 这几段与 DatabaseSessionService 的对应实现逐条同构。两个会话后端给出不同的
    //   安全强度是不可接受的，所以改动其中一个时必须同时看另一个。
    // ------------------------------------------------------------------------

    /// <inheritdoc />
    public async Task<SessionValidationResult> ValidateAsync(Guid sessionId, SessionValidationContext context)
    {
        Check.NotNull(context);

        if (sessionId == Guid.Empty)
        {
            return SessionValidationResult.Invalid;
        }

        var sessionData = await GetSessionDataAsync(sessionId);
        var now = DateTime.UtcNow;

        if (sessionData == null || !IsAlive(sessionData, now))
        {
            return SessionValidationResult.Invalid;
        }

        // ① 设备特征（与数据库实现逐条同构 —— 两个后端给出不同的安全强度是不可接受的）。
        if (_sessionOptions.BindToUserAgent && !SessionBinding.Matches(sessionData.UserAgent, context.UserAgent))
        {
            LogWarning(
                "Session {SessionId} rejected: user-agent fingerprint changed (bound at sign-in, differs now).",
                sessionId);
            return SessionValidationResult.BindingMismatch;
        }

        // ② 来源地址。
        var ipChanged = _sessionOptions.IpChangeBehavior != SessionIpChangeBehavior.Ignore
            && !string.IsNullOrEmpty(context.IpAddress)
            && !string.IsNullOrEmpty(sessionData.IpAddress)
            && !string.Equals(sessionData.IpAddress, context.IpAddress, StringComparison.OrdinalIgnoreCase);

        if (ipChanged && _sessionOptions.IpChangeBehavior == SessionIpChangeBehavior.Revoke)
        {
            LogWarning("Session {SessionId} rejected: source address changed and policy is Revoke.", sessionId);
            return SessionValidationResult.BindingMismatch;
        }

        if (!await TouchAsync(sessionData, context, ipChanged, now))
        {
            return SessionValidationResult.Invalid;
        }

        return SessionValidationResult.Valid;
    }

    /// <inheritdoc />
    public async Task<UserSessionDto?> GetSessionAsync(Guid sessionId)
    {
        if (sessionId == Guid.Empty)
        {
            return null;
        }

        var sessionData = await GetSessionDataAsync(sessionId);
        return sessionData == null ? null : ToDto(sessionData);
    }

    /// <summary>
    /// 会话是不是还活着。判据与数据库实现共用 <see cref="SessionLifetime.IsAlive"/> ——
    /// 两个后端给出不同的安全强度是不可接受的，而「各抄一遍、其中一份漏了一条」没有任何症状。
    /// </summary>
    private bool IsAlive(SessionData sessionData, DateTime now)
        => SessionLifetime.IsAlive(
            sessionData.IsRevoked,
            sessionData.ExpiresAt,
            sessionData.AbsoluteExpiresAt,
            sessionData.LastActivityTime,
            _identityOptions?.Value?.AccountSecurity?.SessionTimeoutMinutes ?? 0,
            now);

    /// <summary>
    /// 续期活动时间（并在地址变化时更新地址、发一条事件）。按 <see cref="ActivityWriteThrottleSeconds"/> 节流。
    /// 返回会话是否仍然有效：写回期间被撤销返回 <c>false</c>（见 <see cref="RevokeSessionDataAsync"/>）。
    /// </summary>
    private async Task<bool> TouchAsync(SessionData sessionData, SessionValidationContext context, bool ipChanged, DateTime now)
    {
        var staleActivity = sessionData.LastActivityTime.AddSeconds(ActivityWriteThrottleSeconds) <= now;
        if (!staleActivity && !ipChanged)
        {
            return true;
        }

        var previousIp = sessionData.IpAddress;

        sessionData.LastActivityTime = now;
        if (ipChanged)
        {
            sessionData.IpAddress = context.IpAddress;
        }

        await SetSessionAsync(sessionData);
        if (await RepairIfRevokedAsync(sessionData))
        {
            return false;
        }

        if (ipChanged && _eventBus != null)
        {
            await _eventBus.PublishAsync(new SessionIpChangedEvent
            {
                UserId = sessionData.UserId,
                SessionId = sessionData.Id,
                PreviousIpAddress = previousIp,
                CurrentIpAddress = context.IpAddress,
                ChangedTime = now
            }, cancellationToken: default);
        }

        return true;
    }

}