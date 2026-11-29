using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Tnzi.Exceptions;
using Tnzi.Identity.Options;
using Tnzi.Identity.Services;
using IdentityOptions = Tnzi.Identity.Options.IdentityOptions;

namespace Tnzi.Identity.IntegrationTests.Services;

/// <summary>
/// 签发时按次指定会话的绝对上限（<see cref="IAuthService.IssueTokenAsync"/> 的 <c>absoluteLifetime</c>），
/// 从签发、落库到刷新整条链跑在真实的 <see cref="AuthService"/>、<see cref="LoginSessionCoordinator"/>、
/// <see cref="AuthTokenService"/> 与会话存储上。两种会话存储各跑一遍同一组用例。
/// </summary>
/// <remarks>
/// <para>
/// 「过了全局上限还能刷新」靠把会话<b>老化</b>来模拟：建立时刻与绝对过期时间一起往回拨 60 天
/// （全局上限 30 天），等同于这条会话已经建立了 60 天、期间一直按时刷新。不设上限的会话没有绝对过期时间可拨，
/// 刷新照常；同样老化的一条按全局配置签发的会话必须被拒 —— 这条对照证明老化真的越过了全局上限。
/// </para>
/// <para>
/// ★ 只用 mock 的会话服务证明不了这里要守的东西：上限是会话服务在建立那一刻算出来、存下来的，
/// 刷新时又是会话服务按存下来的值判死活、夹续期。两种存储各有一份实现，漏掉任何一处都只在那种部署上失效。
/// </para>
/// </remarks>
public abstract class PerIssueSessionLifetimeIntegrationTests : RelationalIdentityIntegrationTestBase
{
    protected const int GlobalAbsoluteLifetimeHours = 720;
    private const int RefreshTokenExpirationDays = 7;
    private static readonly TimeSpan Aged = TimeSpan.FromDays(60);

    private readonly EphemeralDataProtectionProvider _dataProtection = new();
    private int _refreshTokenCounter;

    protected PerIssueSessionLifetimeIntegrationTests()
        : base(
            configureIdentity: options =>
            {
                options.Jwt.EnableRefreshToken = true;
                options.Jwt.RefreshTokenExpirationDays = RefreshTokenExpirationDays;
                options.Jwt.AccessTokenExpirationMinutes = 30;
                options.AccountSecurity.EnableAbnormalLoginDetection = false;
            },
            configureServices: services => services.Configure<SessionOptions>(o =>
            {
                o.AbsoluteLifetimeHours = GlobalAbsoluteLifetimeHours;
                o.EnforceSessionValidation = true;
            }))
    {
    }

    /// <summary>这一组用例所测的会话存储。每次调用返回同一个实例。</summary>
    protected abstract ISessionService Sessions { get; }

    /// <summary>把一条会话老化 <paramref name="by"/>：建立时刻与绝对过期时间（若有）一起往回拨。</summary>
    protected abstract Task AgeSessionAsync(Guid sessionId, TimeSpan by);

    protected AuthService CreateAuthService()
    {
        var tokenService = new Mock<ITokenService>();
        tokenService
            .Setup(x => x.GenerateToken(It.IsAny<User>(), It.IsAny<IList<string>>(), It.IsAny<IEnumerable<System.Security.Claims.Claim>?>(), It.IsAny<Guid?>()))
            .Returns("access-token");
        tokenService
            .Setup(x => x.GenerateRefreshToken())
            .Returns(() => $"refresh-{Interlocked.Increment(ref _refreshTokenCounter)}-{Guid.NewGuid():N}");

        var signInManager = new Mock<SignInManager<User>>(
            UserManager,
            new Mock<IHttpContextAccessor>().Object,
            new Mock<IUserClaimsPrincipalFactory<User>>().Object,
            new Mock<IOptions<Microsoft.AspNetCore.Identity.IdentityOptions>>().Object,
            new Mock<ILogger<SignInManager<User>>>().Object,
            new Mock<IAuthenticationSchemeProvider>().Object,
            new Mock<IUserConfirmation<User>>().Object);

        var identityOptions = ServiceProvider.GetRequiredService<IOptionsMonitor<IdentityOptions>>();

        return new AuthService(
            UserManager,
            signInManager.Object,
            tokenService.Object,
            identityOptions,
            ServiceProvider,
            EventBusMock.Object,
            authTokenService: new AuthTokenService(CreateRepository<AuthToken>(), _dataProtection, ServiceProvider),
            sessionService: Sessions,
            loginSessionCoordinator: new LoginSessionCoordinator(ServiceProvider, identityOptions, Sessions));
    }

    private async Task<(TokenResult Tokens, UserSessionDto Session)> IssueAsync(User user, SessionAbsoluteLifetime? absoluteLifetime)
    {
        var issued = await CreateAuthService().IssueTokenAsync(user, LoginMethod.Password, absoluteLifetime: absoluteLifetime);
        Assert.True(issued.Succeeded, issued.Message);

        var session = Assert.Single((await Sessions.GetUserSessionsAsync(user.Id)).Data!);
        return (issued.Data!, session);
    }

    private async Task<UserSessionDto> ReadSessionAsync(Guid sessionId)
    {
        DbContext.ChangeTracker.Clear();
        var session = await Sessions.GetSessionAsync(sessionId);
        Assert.NotNull(session);
        return session;
    }

    /// <summary>不指定：照全局配置封顶，与没有这个参数时一样。</summary>
    [Fact]
    public async Task WithoutAPerIssueLifetime_TheGlobalCapApplies()
    {
        var user = await CreateUserAsync();

        var (_, session) = await IssueAsync(user, absoluteLifetime: null);

        Assert.NotNull(session.AbsoluteExpiresAt);
        Assert.Equal(DateTime.UtcNow.AddHours(GlobalAbsoluteLifetimeHours), session.AbsoluteExpiresAt!.Value, TimeSpan.FromMinutes(1));
        Assert.Equal(DateTime.UtcNow.AddDays(RefreshTokenExpirationDays), session.ExpiresAt!.Value, TimeSpan.FromMinutes(1));
    }

    /// <summary>指定一个比全局配置长的时长：上限就是它。</summary>
    [Fact]
    public async Task APerIssueDuration_LongerThanTheGlobalCap_IsTheCap()
    {
        var user = await CreateUserAsync();

        var (_, session) = await IssueAsync(user, SessionAbsoluteLifetime.Of(TimeSpan.FromDays(365)));

        Assert.Equal(DateTime.UtcNow.AddDays(365), session.AbsoluteExpiresAt!.Value, TimeSpan.FromMinutes(1));
    }

    /// <summary>
    /// 指定一个比刷新周期还短的时长：上限是它，滑动过期也被夹在它之内 ——
    /// 并发计数读的是 <c>ExpiresAt</c>，不夹的话这条会话死了以后还占着名额。
    /// </summary>
    [Fact]
    public async Task APerIssueDuration_ShorterThanTheRefreshWindow_ClampsExpiresAt()
    {
        var user = await CreateUserAsync();

        var (_, session) = await IssueAsync(user, SessionAbsoluteLifetime.Of(TimeSpan.FromHours(2)));

        Assert.Equal(DateTime.UtcNow.AddHours(2), session.AbsoluteExpiresAt!.Value, TimeSpan.FromMinutes(1));
        Assert.Equal(session.AbsoluteExpiresAt, session.ExpiresAt);
    }

    /// <summary>不设上限：没有绝对过期时间，滑动过期照常是刷新周期。</summary>
    [Fact]
    public async Task AnUnboundedSession_HasNoAbsoluteExpiry()
    {
        var user = await CreateUserAsync();

        var (_, session) = await IssueAsync(user, SessionAbsoluteLifetime.Unbounded);

        Assert.Null(session.AbsoluteExpiresAt);
        Assert.Equal(DateTime.UtcNow.AddDays(RefreshTokenExpirationDays), session.ExpiresAt!.Value, TimeSpan.FromMinutes(1));
    }

    /// <summary>
    /// ★★ 不设上限的会话建立 60 天之后（全局上限 30 天）照样能刷新，而且能一直刷下去：
    /// 每次刷新把滑动过期推到「现在 + 刷新周期」，绝对过期时间始终为空。
    /// </summary>
    [Fact]
    public async Task AnUnboundedSession_KeepsRefreshingPastTheGlobalCap()
    {
        var user = await CreateUserAsync();
        var (tokens, session) = await IssueAsync(user, SessionAbsoluteLifetime.Unbounded);
        await AgeSessionAsync(session.Id, Aged);

        var refreshToken = tokens.RefreshToken;
        for (var round = 0; round < 3; round++)
        {
            var refreshed = await CreateAuthService().RefreshTokenAsync(refreshToken);

            Assert.True(refreshed.Succeeded, $"refresh {round + 1}: {refreshed.Message}");
            Assert.NotEqual(refreshToken, refreshed.Data!.RefreshToken);
            refreshToken = refreshed.Data.RefreshToken;
        }

        var renewed = await ReadSessionAsync(session.Id);
        Assert.Null(renewed.AbsoluteExpiresAt);
        Assert.Equal(DateTime.UtcNow.AddDays(RefreshTokenExpirationDays), renewed.ExpiresAt!.Value, TimeSpan.FromMinutes(1));
        Assert.True(renewed.CreationTime < DateTime.UtcNow.AddHours(-GlobalAbsoluteLifetimeHours));
        Assert.True(await Sessions.IsSessionValidAsync(session.Id));
    }

    /// <summary>对照：按全局配置签发、同样老化 60 天的会话刷新被拒。证明老化确实越过了全局上限。</summary>
    [Fact]
    public async Task AGloballyCappedSession_AgedTheSame_CannotRefresh()
    {
        var user = await CreateUserAsync();
        var (tokens, session) = await IssueAsync(user, absoluteLifetime: null);
        await AgeSessionAsync(session.Id, Aged);

        var refreshed = await CreateAuthService().RefreshTokenAsync(tokens.RefreshToken);

        Assert.False(refreshed.Succeeded);
        Assert.Equal(401, refreshed.Code);
        Assert.Equal(ErrorCodes.IDENTITY_SESSION_REVOKED, refreshed.ErrorCode);
    }

    /// <summary>不设上限的会话唯一的终点是撤销：撤销之后刷新被拒，它也出现在用户的会话列表里可供撤销。</summary>
    [Fact]
    public async Task AnUnboundedSession_EndsWhenRevoked()
    {
        var user = await CreateUserAsync();
        var (tokens, session) = await IssueAsync(user, SessionAbsoluteLifetime.Unbounded);
        await AgeSessionAsync(session.Id, Aged);

        Assert.True((await Sessions.RevokeSessionAsync(session.Id)).Succeeded);
        var refreshed = await CreateAuthService().RefreshTokenAsync(tokens.RefreshToken);

        Assert.False(refreshed.Succeeded);
        Assert.Equal(ErrorCodes.IDENTITY_SESSION_REVOKED, refreshed.ErrorCode);
    }

    /// <summary>
    /// 老化 60 天（越过全局上限）的不设上限会话照样在「撤销该用户全部会话」的范围里：
    /// 改密、停用账号、登出其它设备走的都是这一条。撤销之后刷新被拒。
    /// </summary>
    [Fact]
    public async Task AnAgedUnboundedSession_IsRevokedByRevokeAll()
    {
        var user = await CreateUserAsync();
        var (tokens, session) = await IssueAsync(user, SessionAbsoluteLifetime.Unbounded);
        await AgeSessionAsync(session.Id, Aged);
        var refreshed = await CreateAuthService().RefreshTokenAsync(tokens.RefreshToken);
        Assert.True(refreshed.Succeeded, refreshed.Message);

        Assert.True((await Sessions.RevokeAllSessionsAsync(user.Id)).Succeeded);

        Assert.False(await Sessions.IsSessionValidAsync(session.Id));
        var afterRevoke = await CreateAuthService().RefreshTokenAsync(refreshed.Data!.RefreshToken);
        Assert.False(afterRevoke.Succeeded);
        Assert.Equal(ErrorCodes.IDENTITY_SESSION_REVOKED, afterRevoke.ErrorCode);
    }
}

/// <summary>数据库会话存储（<see cref="DatabaseSessionService"/>）。</summary>
public sealed class DatabasePerIssueSessionLifetimeIntegrationTests : PerIssueSessionLifetimeIntegrationTests
{
    private ISessionService? _sessions;

    protected override ISessionService Sessions
        => _sessions ??= new DatabaseSessionService(
            CreateRepository<UserSession>(), ServiceProvider, new UserTenantScopeProvider(CreateRepository<User>()));

    protected override async Task AgeSessionAsync(Guid sessionId, TimeSpan by)
    {
        DbContext.ChangeTracker.Clear();
        var row = await DbContext.UserSessions.SingleAsync(s => s.Id == sessionId);
        row.CreationTime -= by;
        row.AbsoluteExpiresAt -= by;
        await SaveChangesAsync();
        DbContext.ChangeTracker.Clear();

        // 校验结果有一个短缓存（按会话 id），老化之后要让下一次校验读到库里的新值。
        await Cache.RemoveAsync("identity:session:valid:" + sessionId.ToString("N"));
    }
}

/// <summary>分布式缓存会话存储（<see cref="DistributedSessionService"/>，即 Redis 模式）。</summary>
public sealed class DistributedPerIssueSessionLifetimeIntegrationTests : PerIssueSessionLifetimeIntegrationTests
{
    private const string KeyPrefix = "Test:Session";

    private readonly RecordingDistributedCache _cache = new(
        new MemoryDistributedCache(Microsoft.Extensions.Options.Options.Create(new MemoryDistributedCacheOptions())));

    private ISessionService? _sessions;

    protected override ISessionService Sessions
        => _sessions ??= CreateSessionService(ServiceProvider.GetRequiredService<IOptionsMonitor<IdentityOptions>>().CurrentValue);

    private DistributedSessionService CreateSessionService(IdentityOptions identityOptions)
    {
        var snapshot = new Mock<IOptionsSnapshot<IdentityOptions>>();
        snapshot.Setup(x => x.Value).Returns(identityOptions);

        return new DistributedSessionService(
            _cache,
            Microsoft.Extensions.Options.Options.Create(new SessionOptions
            {
                RedisKeyPrefix = KeyPrefix,
                AbsoluteLifetimeHours = GlobalAbsoluteLifetimeHours,
            }),
            ServiceProvider,
            new UserTenantScopeProvider(CreateRepository<User>()),
            identityOptions: snapshot.Object);
    }

    private static string IndexKey(Guid userId) => $"{KeyPrefix}:User:{userId}";

    protected override async Task AgeSessionAsync(Guid sessionId, TimeSpan by)
    {
        var key = $"{KeyPrefix}:{sessionId}";
        var json = await _cache.GetStringAsync(key);
        Assert.NotNull(json);

        var record = JsonNode.Parse(json)!.AsObject();
        record["creationTime"] = record["creationTime"]!.GetValue<DateTime>() - by;
        if (record["absoluteExpiresAt"] is { } absolute)
        {
            record["absoluteExpiresAt"] = absolute.GetValue<DateTime>() - by;
        }

        await _cache.SetStringAsync(key, record.ToJsonString());
    }

    /// <summary>
    /// ★ 用户会话索引有自己的过期时间。刷新必须推后它：否则一条靠刷新活得比索引久的会话从用户的会话列表里消失，
    /// 「撤销该用户全部会话」（改密码、停用账号）也撤不到它，而它自己照样有效。
    /// 推后用 <c>RefreshAsync</c> 而不是重写索引：没有分布式锁时，重写会覆盖并发登录刚加进去的会话。
    /// </summary>
    [Fact]
    public async Task ARefresh_SlidesTheUserSessionIndexWithoutRewritingIt()
    {
        var user = await CreateUserAsync();
        var issued = await CreateAuthService().IssueTokenAsync(
            user, LoginMethod.Password, absoluteLifetime: SessionAbsoluteLifetime.Unbounded);
        Assert.True(issued.Succeeded, issued.Message);
        var writesAfterIssue = _cache.WritesTo(IndexKey(user.Id));
        var refreshesAfterIssue = _cache.RefreshesOf(IndexKey(user.Id));

        var refreshed = await CreateAuthService().RefreshTokenAsync(issued.Data!.RefreshToken);

        Assert.True(refreshed.Succeeded, refreshed.Message);
        Assert.Equal(writesAfterIssue, _cache.WritesTo(IndexKey(user.Id)));
        Assert.Equal(refreshesAfterIssue + 1, _cache.RefreshesOf(IndexKey(user.Id)));
        Assert.Single((await Sessions.GetUserSessionsAsync(user.Id)).Data!);
    }

    /// <summary>索引过期了（或是升级前写下、到期的旧索引），续期把这条会话加回去，而不是推后一个不存在的键。</summary>
    [Fact]
    public async Task ARefresh_RestoresTheSessionToAnExpiredIndex()
    {
        var user = await CreateUserAsync();
        var issued = await CreateAuthService().IssueTokenAsync(
            user, LoginMethod.Password, absoluteLifetime: SessionAbsoluteLifetime.Unbounded);
        Assert.True(issued.Succeeded, issued.Message);
        await _cache.RemoveAsync(IndexKey(user.Id));
        Assert.Empty((await Sessions.GetUserSessionsAsync(user.Id)).Data!);

        var refreshed = await CreateAuthService().RefreshTokenAsync(issued.Data!.RefreshToken);

        Assert.True(refreshed.Succeeded, refreshed.Message);
        Assert.Single((await Sessions.GetUserSessionsAsync(user.Id)).Data!);
    }

    /// <summary>
    /// 索引是滑动过期，时长取 30 天与「刷新令牌周期 + 1 天」里更长的那个：刷新周期 60 天时，
    /// 一条离线 31 到 59 天、还能刷新的会话的索引不能先过期。
    /// </summary>
    [Theory]
    [InlineData(7, 30)]
    [InlineData(29, 30)]
    [InlineData(60, 61)]
    public async Task TheUserSessionIndex_OutlivesTheRefreshWindow(int refreshTokenExpirationDays, int expectedIndexDays)
    {
        var identityOptions = new IdentityOptions { Jwt = { RefreshTokenExpirationDays = refreshTokenExpirationDays } };
        var userId = Guid.NewGuid();

        await CreateSessionService(identityOptions).CreateSessionAsync(
            userId, "Device", "203.0.113.10", "Agent/1.0", DateTime.UtcNow.AddDays(refreshTokenExpirationDays), SessionAbsoluteLifetime.Unbounded);

        var options = _cache.LastOptionsFor(IndexKey(userId));
        Assert.NotNull(options);
        Assert.Equal(TimeSpan.FromDays(expectedIndexDays), options.SlidingExpiration);
        Assert.Null(options.AbsoluteExpiration);
        Assert.Null(options.AbsoluteExpirationRelativeToNow);
    }

    /// <summary>记下每个键被写了几次（连同最后一次写的选项）、被续了几次，其余原样转给内层缓存。</summary>
    private sealed class RecordingDistributedCache(IDistributedCache inner) : IDistributedCache
    {
        private readonly System.Collections.Concurrent.ConcurrentDictionary<string, int> _writes = new();
        private readonly System.Collections.Concurrent.ConcurrentDictionary<string, int> _refreshes = new();
        private readonly System.Collections.Concurrent.ConcurrentDictionary<string, DistributedCacheEntryOptions> _options = new();

        public int WritesTo(string key) => _writes.TryGetValue(key, out var count) ? count : 0;

        public int RefreshesOf(string key) => _refreshes.TryGetValue(key, out var count) ? count : 0;

        public DistributedCacheEntryOptions? LastOptionsFor(string key) => _options.TryGetValue(key, out var options) ? options : null;

        public byte[]? Get(string key) => inner.Get(key);

        public Task<byte[]?> GetAsync(string key, CancellationToken token = default) => inner.GetAsync(key, token);

        public void Refresh(string key)
        {
            _refreshes.AddOrUpdate(key, 1, (_, count) => count + 1);
            inner.Refresh(key);
        }

        public Task RefreshAsync(string key, CancellationToken token = default)
        {
            _refreshes.AddOrUpdate(key, 1, (_, count) => count + 1);
            return inner.RefreshAsync(key, token);
        }

        public void Remove(string key) => inner.Remove(key);

        public Task RemoveAsync(string key, CancellationToken token = default) => inner.RemoveAsync(key, token);

        public void Set(string key, byte[] value, DistributedCacheEntryOptions options)
        {
            Record(key, options);
            inner.Set(key, value, options);
        }

        public Task SetAsync(string key, byte[] value, DistributedCacheEntryOptions options, CancellationToken token = default)
        {
            Record(key, options);
            return inner.SetAsync(key, value, options, token);
        }

        private void Record(string key, DistributedCacheEntryOptions options)
        {
            _writes.AddOrUpdate(key, 1, (_, count) => count + 1);
            _options[key] = options;
        }
    }
}
