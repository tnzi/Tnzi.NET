using IdentityOptions = Tnzi.Identity.Options.IdentityOptions;

namespace Tnzi.Identity.Tests;

/// <summary>
/// LoginSessionCoordinator 测试 —— 多设备/单设备/限并发策略在**建立会话时**统一处理，
/// Replace 采用"先建后撤其余"（并发竞态下也收敛），Reject 达上限拒绝本次登录。
/// </summary>
public class LoginSessionCoordinatorTests
{
    private readonly Mock<ISessionService> _sessionServiceMock = new();
    private readonly Mock<IOptionsMonitor<IdentityOptions>> _optionsMock = new();
    private readonly Mock<IServiceProvider> _serviceProviderMock = new();
    private readonly Mock<ISessionRevocationService> _revocationMock = new();
    private readonly Guid _newSessionId = Guid.NewGuid();

    public LoginSessionCoordinatorTests()
    {
        var loggerFactory = new Mock<ILoggerFactory>();
        loggerFactory.Setup(x => x.CreateLogger(It.IsAny<string>())).Returns(new Mock<ILogger>().Object);
        _serviceProviderMock.Setup(x => x.GetService(typeof(ILoggerFactory))).Returns(loggerFactory.Object);

        _sessionServiceMock
            .Setup(x => x.CreateSessionAsync(It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<DateTime?>(), It.IsAny<SessionAbsoluteLifetime?>()))
            .ReturnsAsync(_newSessionId);
        _sessionServiceMock
            .Setup(x => x.RevokeAllSessionsAsync(It.IsAny<Guid>(), It.IsAny<Guid?>()))
            .ReturnsAsync(Result.Success());
        _sessionServiceMock
            .Setup(x => x.RevokeSessionAsync(It.IsAny<Guid>()))
            .ReturnsAsync(Result.Success());
    }

    private LoginSessionCoordinator CreateCoordinator(bool withSessionService = true)
        => new(_serviceProviderMock.Object, _optionsMock.Object,
            withSessionService ? _sessionServiceMock.Object : null, userAgentParser: null,
            sessionRevocation: _revocationMock.Object);

    private void SetOptions(MultiLoginOptions multi)
        => _optionsMock.Setup(x => x.CurrentValue).Returns(new IdentityOptions
        {
            Jwt = new JwtOptions { EnableRefreshToken = true, RefreshTokenExpirationDays = 7 },
            MultiLogin = multi
        });

    private void SetExistingSessions(params UserSessionDto[] sessions)
        => _sessionServiceMock
            .Setup(x => x.GetUserSessionsAsync(It.IsAny<Guid>(), It.IsAny<bool>()))
            .ReturnsAsync(Result<IEnumerable<UserSessionDto>>.Success(sessions));

    private static UserSessionDto Session(DateTime lastActivity)
        => new() { Id = Guid.NewGuid(), IsRevoked = false, LastActivityTime = lastActivity };

    [Fact]
    public async Task EstablishAsync_WithoutSessionService_ReturnsEmptyGuid()
    {
        SetOptions(new MultiLoginOptions());
        var coordinator = CreateCoordinator(withSessionService: false);

        var result = await coordinator.EstablishAsync(Guid.NewGuid());

        result.Succeeded.ShouldBeTrue();
        result.Data.ShouldBe(Guid.Empty);
    }

    [Fact]
    public async Task EstablishAsync_SingleDevice_Replace_CreatesSessionAndRevokesOthers()
    {
        SetOptions(new MultiLoginOptions { AllowMultiLogin = false, OnConflict = LoginConflictPolicy.Replace });
        var existing = Session(DateTime.UtcNow.AddMinutes(-5));
        SetExistingSessions(existing);
        var coordinator = CreateCoordinator();

        var result = await coordinator.EstablishAsync(Guid.NewGuid());

        result.Succeeded.ShouldBeTrue();
        result.Data.ShouldBe(_newSessionId);
        // 先建后撤：逐条撤销除新会话外的旧会话，**连同它们的刷新令牌**（走撤销出口）。
        _revocationMock.Verify(
            x => x.RevokeSessionAsync(existing.Id, SessionRevocationReason.MultiLoginReplaced),
            Times.Once);
        _revocationMock.Verify(
            x => x.RevokeSessionAsync(_newSessionId, It.IsAny<SessionRevocationReason>()),
            Times.Never);
    }

    /// <summary>签发方按次指定的绝对上限原样交给会话服务（上限由会话服务在建立时算出并存下）。</summary>
    [Fact]
    public async Task EstablishAsync_PassesThePerIssueAbsoluteLifetimeToTheSessionService()
    {
        SetOptions(new MultiLoginOptions());
        var lifetime = SessionAbsoluteLifetime.Unbounded;

        var result = await CreateCoordinator().EstablishAsync(Guid.NewGuid(), lifetime);

        result.Succeeded.ShouldBeTrue();
        _sessionServiceMock.Verify(x => x.CreateSessionAsync(
            It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<DateTime?>(), lifetime), Times.Once);
    }

    /// <summary>不指定时交给会话服务的是 null（按全局配置），与没有这个参数时一样。</summary>
    [Fact]
    public async Task EstablishAsync_WithoutAPerIssueLifetime_PassesNull()
    {
        SetOptions(new MultiLoginOptions());

        await CreateCoordinator().EstablishAsync(Guid.NewGuid());

        _sessionServiceMock.Verify(x => x.CreateSessionAsync(
            It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<DateTime?>(), null), Times.Once);
    }

    [Fact]
    public async Task EstablishAsync_SingleDevice_Reject_WithExistingSession_Fails()
    {
        SetOptions(new MultiLoginOptions { AllowMultiLogin = false, OnConflict = LoginConflictPolicy.Reject });
        SetExistingSessions(Session(DateTime.UtcNow.AddMinutes(-5)));
        var coordinator = CreateCoordinator();

        var result = await coordinator.EstablishAsync(Guid.NewGuid());

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(403);
        result.ErrorCode.ShouldBe(ErrorCodes.IDENTITY_SESSION_ALREADY_ACTIVE);
        // 拒绝时不应创建新会话。
        _sessionServiceMock.Verify(x => x.CreateSessionAsync(
            It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<DateTime?>(), It.IsAny<SessionAbsoluteLifetime?>()), Times.Never);
    }

    [Fact]
    public async Task EstablishAsync_MaxConcurrent_Reject_AtLimit_Fails()
    {
        SetOptions(new MultiLoginOptions { AllowMultiLogin = true, MaxConcurrentSessions = 2, OnConflict = LoginConflictPolicy.Reject });
        SetExistingSessions(Session(DateTime.UtcNow.AddMinutes(-5)), Session(DateTime.UtcNow.AddMinutes(-3)));
        var coordinator = CreateCoordinator();

        var result = await coordinator.EstablishAsync(Guid.NewGuid());

        result.Succeeded.ShouldBeFalse();
        result.ErrorCode.ShouldBe(ErrorCodes.IDENTITY_SESSION_LIMIT_REACHED);
    }

    [Fact]
    public async Task EstablishAsync_MaxConcurrent_Replace_OverLimit_RevokesOldest()
    {
        var oldest = Session(DateTime.UtcNow.AddMinutes(-30));
        var newer = Session(DateTime.UtcNow.AddMinutes(-5));
        SetOptions(new MultiLoginOptions { AllowMultiLogin = true, MaxConcurrentSessions = 2, OnConflict = LoginConflictPolicy.Replace });
        SetExistingSessions(oldest, newer);
        var coordinator = CreateCoordinator();

        var result = await coordinator.EstablishAsync(Guid.NewGuid());

        result.Succeeded.ShouldBeTrue();
        // 已有 2 + 新 1 = 3 > 上限 2 → 撤销最旧的 1 个（且只撤最旧那个），连同它的刷新令牌。
        _revocationMock.Verify(
            x => x.RevokeSessionAsync(oldest.Id, SessionRevocationReason.MultiLoginReplaced), Times.Once);
        _revocationMock.Verify(
            x => x.RevokeSessionAsync(newer.Id, It.IsAny<SessionRevocationReason>()), Times.Never);
    }

    /// <summary>
    /// 会话表在本次建会话之前与之后的样子：模拟另一台设备的并发登录恰好落在「读快照」与「建会话」之间。
    /// </summary>
    private void SetSessionsAroundCreation(UserSessionDto[] before, UserSessionDto[] after)
    {
        var created = false;
        _sessionServiceMock
            .Setup(x => x.CreateSessionAsync(It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<DateTime?>(), It.IsAny<SessionAbsoluteLifetime?>()))
            .Callback(() => created = true)
            .ReturnsAsync(_newSessionId);
        _sessionServiceMock
            .Setup(x => x.GetUserSessionsAsync(It.IsAny<Guid>(), It.IsAny<bool>()))
            .ReturnsAsync(() => Result<IEnumerable<UserSessionDto>>.Success(created ? after : before));
    }

    /// <summary>
    /// ★★ 单设备 + Reject：两台设备同时登录，两边都读到 0 条、各建一条，此前收场时有两条活会话。
    /// 建完复核一次「除我之外」的会话，看见对方就撤掉自己这条并按同一句话拒绝。
    /// </summary>
    [Fact]
    public async Task EstablishAsync_SingleDevice_Reject_WhenAConcurrentSignInLandsFirst_WithdrawsTheNewSession()
    {
        SetOptions(new MultiLoginOptions { AllowMultiLogin = false, OnConflict = LoginConflictPolicy.Reject });
        var concurrent = Session(DateTime.UtcNow);
        SetSessionsAroundCreation(before: [], after: [concurrent, new UserSessionDto { Id = _newSessionId, LastActivityTime = DateTime.UtcNow }]);
        var coordinator = CreateCoordinator();

        var result = await coordinator.EstablishAsync(Guid.NewGuid());

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(403);
        result.ErrorCode.ShouldBe(ErrorCodes.IDENTITY_SESSION_ALREADY_ACTIVE);
        _sessionServiceMock.Verify(x => x.RevokeSessionAsync(_newSessionId), Times.Once);
        _sessionServiceMock.Verify(x => x.RevokeSessionAsync(concurrent.Id), Times.Never);
    }

    /// <summary>限并发 + Reject 同理：快照里还差一个名额，建完一数已经满了。</summary>
    [Fact]
    public async Task EstablishAsync_MaxConcurrent_Reject_WhenAConcurrentSignInTakesTheLastSlot_WithdrawsTheNewSession()
    {
        SetOptions(new MultiLoginOptions { AllowMultiLogin = true, MaxConcurrentSessions = 2, OnConflict = LoginConflictPolicy.Reject });
        var first = Session(DateTime.UtcNow.AddMinutes(-5));
        var concurrent = Session(DateTime.UtcNow);
        SetSessionsAroundCreation(before: [first], after: [first, concurrent]);
        var coordinator = CreateCoordinator();

        var result = await coordinator.EstablishAsync(Guid.NewGuid());

        result.Succeeded.ShouldBeFalse();
        result.ErrorCode.ShouldBe(ErrorCodes.IDENTITY_SESSION_LIMIT_REACHED);
        _sessionServiceMock.Verify(x => x.RevokeSessionAsync(_newSessionId), Times.Once);
    }

    /// <summary>对照组：复核时只有自己这一条，照常放行，什么都不撤。</summary>
    [Fact]
    public async Task EstablishAsync_SingleDevice_Reject_WithNoOtherSessionAfterCreation_Succeeds()
    {
        SetOptions(new MultiLoginOptions { AllowMultiLogin = false, OnConflict = LoginConflictPolicy.Reject });
        SetSessionsAroundCreation(before: [], after: [new UserSessionDto { Id = _newSessionId, LastActivityTime = DateTime.UtcNow }]);
        var coordinator = CreateCoordinator();

        var result = await coordinator.EstablishAsync(Guid.NewGuid());

        result.Succeeded.ShouldBeTrue();
        result.Data.ShouldBe(_newSessionId);
        _sessionServiceMock.Verify(x => x.RevokeSessionAsync(It.IsAny<Guid>()), Times.Never);
    }

    /// <summary>
    /// 限并发 + Replace：超出几条按建完之后重读的集合算。此前用建之前的快照，并发的两次登录都只挤掉同一条最旧的，
    /// 收场时比上限多一条。
    /// </summary>
    [Fact]
    public async Task EstablishAsync_MaxConcurrent_Replace_CountsTheSurplusAfterCreation()
    {
        SetOptions(new MultiLoginOptions { AllowMultiLogin = true, MaxConcurrentSessions = 2, OnConflict = LoginConflictPolicy.Replace });
        var oldest = Session(DateTime.UtcNow.AddMinutes(-30));
        var newer = Session(DateTime.UtcNow.AddMinutes(-5));
        var concurrent = Session(DateTime.UtcNow.AddSeconds(-1));
        SetSessionsAroundCreation(before: [oldest, newer], after: [oldest, newer, concurrent]);
        var coordinator = CreateCoordinator();

        var result = await coordinator.EstablishAsync(Guid.NewGuid());

        result.Succeeded.ShouldBeTrue();
        // 其余 3 + 新 1 = 4，上限 2 → 撤最旧的两条，留下并发的那条与自己。
        _revocationMock.Verify(x => x.RevokeSessionAsync(oldest.Id, SessionRevocationReason.MultiLoginReplaced), Times.Once);
        _revocationMock.Verify(x => x.RevokeSessionAsync(newer.Id, SessionRevocationReason.MultiLoginReplaced), Times.Once);
        _revocationMock.Verify(x => x.RevokeSessionAsync(concurrent.Id, It.IsAny<SessionRevocationReason>()), Times.Never);
    }

    [Fact]
    public async Task EstablishAsync_MultiLoginUnlimited_JustCreates()
    {
        SetOptions(new MultiLoginOptions { AllowMultiLogin = true, MaxConcurrentSessions = 0 });
        SetExistingSessions(Session(DateTime.UtcNow.AddMinutes(-5)));
        var coordinator = CreateCoordinator();

        var result = await coordinator.EstablishAsync(Guid.NewGuid());

        result.Succeeded.ShouldBeTrue();
        result.Data.ShouldBe(_newSessionId);
        _sessionServiceMock.Verify(x => x.RevokeAllSessionsAsync(It.IsAny<Guid>(), It.IsAny<Guid?>()), Times.Never);
        _sessionServiceMock.Verify(x => x.RevokeSessionAsync(It.IsAny<Guid>()), Times.Never);
    }
}


/// <summary>
/// 多登录策略踢人时，<b>刷新令牌必须跟着一起作废</b>。
/// </summary>
/// <remarks>
/// ★★ 只调 <c>ISessionService.RevokeSessionAsync</c> 的话，会话行被标成已撤销而绑定其上的
/// 刷新令牌原样留在库里 —— 「被踢的设备进不来」就完全押在 <c>EnforceSessionValidation</c>
/// 这个逃生开关上。一旦有人把它关掉，被踢的设备能用旧刷新令牌换一枚全新的 access token，
/// <b>单设备登录与限并发一起变成装饰</b>，而管理端的会话列表看上去一切正常。
/// </remarks>
public class LoginSessionCoordinatorRevocationTests
{
    private readonly Mock<ISessionService> _sessionServiceMock = new();
    private readonly Mock<ISessionRevocationService> _revocationMock = new();
    private readonly Mock<IOptionsMonitor<IdentityOptions>> _optionsMock = new();
    private readonly Guid _newSessionId = Guid.NewGuid();
    private readonly LoginSessionCoordinator _coordinator;

    public LoginSessionCoordinatorRevocationTests()
    {
        var serviceProvider = new Mock<IServiceProvider>();
        var loggerFactory = new Mock<ILoggerFactory>();
        loggerFactory.Setup(x => x.CreateLogger(It.IsAny<string>())).Returns(new Mock<ILogger>().Object);
        serviceProvider.Setup(x => x.GetService(typeof(ILoggerFactory))).Returns(loggerFactory.Object);

        _sessionServiceMock
            .Setup(x => x.CreateSessionAsync(It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<DateTime?>(), It.IsAny<SessionAbsoluteLifetime?>()))
            .ReturnsAsync(_newSessionId);

        _coordinator = new LoginSessionCoordinator(
            serviceProvider.Object, _optionsMock.Object, _sessionServiceMock.Object,
            userAgentParser: null, sessionRevocation: _revocationMock.Object);
    }

    private void SetOptions(MultiLoginOptions multi)
        => _optionsMock.Setup(x => x.CurrentValue).Returns(new IdentityOptions
        {
            Jwt = new JwtOptions { EnableRefreshToken = true, RefreshTokenExpirationDays = 7 },
            MultiLogin = multi
        });

    private void SetExistingSessions(params UserSessionDto[] sessions)
        => _sessionServiceMock
            .Setup(x => x.GetUserSessionsAsync(It.IsAny<Guid>(), It.IsAny<bool>()))
            .ReturnsAsync(Result<IEnumerable<UserSessionDto>>.Success(sessions));

    /// <summary>单设备登录：踢掉其余会话要走撤销出口（连带删刷新令牌），保留刚建的这条。</summary>
    [Fact]
    public async Task SingleDevice_KicksOthersThroughTheRevocationExit()
    {
        SetOptions(new MultiLoginOptions { AllowMultiLogin = false, OnConflict = LoginConflictPolicy.Replace });
        var now = DateTime.UtcNow;
        var other = new UserSessionDto { Id = Guid.NewGuid(), LastActivityTime = now, ExpiresAt = now.AddDays(7) };
        SetExistingSessions(other);

        await _coordinator.EstablishAsync(Guid.NewGuid());

        _revocationMock.Verify(
            x => x.RevokeSessionAsync(other.Id, SessionRevocationReason.MultiLoginReplaced), Times.Once);
        _sessionServiceMock.Verify(x => x.RevokeSessionAsync(It.IsAny<Guid>()), Times.Never);
        _sessionServiceMock.Verify(
            x => x.RevokeAllSessionsAsync(It.IsAny<Guid>(), It.IsAny<Guid?>()), Times.Never);
    }

    /// <summary>限并发：挤掉最旧的那条同样走撤销出口。</summary>
    [Fact]
    public async Task ConcurrencyLimit_KicksOldestThroughTheRevocationExit()
    {
        SetOptions(new MultiLoginOptions
        {
            AllowMultiLogin = true,
            OnConflict = LoginConflictPolicy.Replace,
            MaxConcurrentSessions = 2,
        });

        var now = DateTime.UtcNow;
        var oldest = new UserSessionDto { Id = Guid.NewGuid(), LastActivityTime = now.AddHours(-3), ExpiresAt = now.AddDays(7) };
        var newer = new UserSessionDto { Id = Guid.NewGuid(), LastActivityTime = now.AddMinutes(-5), ExpiresAt = now.AddDays(7) };
        SetExistingSessions(oldest, newer);

        await _coordinator.EstablishAsync(Guid.NewGuid());

        _revocationMock.Verify(
            x => x.RevokeSessionAsync(oldest.Id, SessionRevocationReason.MultiLoginReplaced), Times.Once);
        _revocationMock.Verify(
            x => x.RevokeSessionAsync(newer.Id, It.IsAny<SessionRevocationReason>()), Times.Never);
        _sessionServiceMock.Verify(x => x.RevokeSessionAsync(It.IsAny<Guid>()), Times.Never);
    }

    /// <summary>
    /// ★ 并发计数要排掉已经超过绝对上限的会话 —— 它在每请求校验里早已判死，
    /// 却还占着名额，症状是「明明只登了一台设备，却说已达上限」。
    /// </summary>
    [Fact]
    public async Task AbsolutelyExpiredSessions_DoNotOccupyASlot()
    {
        SetOptions(new MultiLoginOptions
        {
            AllowMultiLogin = true,
            OnConflict = LoginConflictPolicy.Reject,
            MaxConcurrentSessions = 1,
        });

        var now = DateTime.UtcNow;
        SetExistingSessions(new UserSessionDto
        {
            Id = Guid.NewGuid(),
            LastActivityTime = now,
            ExpiresAt = now.AddDays(7),          // 滑动窗口还没到
            AbsoluteExpiresAt = now.AddMinutes(-1), // 但绝对上限过了
        });

        var result = await _coordinator.EstablishAsync(Guid.NewGuid());

        result.Succeeded.ShouldBeTrue();
    }
}
