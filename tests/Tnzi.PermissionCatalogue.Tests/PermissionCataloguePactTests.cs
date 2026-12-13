using System.Reflection;
using Tnzi.AI.Channels.Permissions;
using Tnzi.AI.Cli.Permissions;
using Tnzi.Signing.Permissions;
using Tnzi.AspNetCore.Mvc;
using Tnzi.Authorization.Permissions;
using Tnzi.Security.Authorization;
using Tnzi.AI.Mcp.Permissions;
using Tnzi.AI.Permissions;
using Tnzi.AI.Engine.Permissions;
using Tnzi.AI.Rag.Permissions;
using Tnzi.AI.Sandbox.Permissions;
using Tnzi.AI.Skills.Permissions;
using Tnzi.AI.Workflow.Permissions;
using Tnzi.AspNetCore.Permissions;
using Tnzi.Audit.Permissions;
using Tnzi.Chat.Permissions;
using Tnzi.Feature.Permissions;
using Tnzi.Finance.Permissions;
using Tnzi.Finance.Banking.Permissions;
using Tnzi.Finance.Recurring.Permissions;
using Tnzi.Authorization.DataAuth.Permissions;
using Tnzi.Finance.Offers.Permissions;
using Tnzi.Finance.Payroll.Permissions;
using Tnzi.Hangfire.Permissions;
using Tnzi.HealthChecks.Permissions;
using Tnzi.Identity.Permissions;
using Tnzi.Identity.Organization.Permissions;
using Tnzi.Identity.OpenIdConnect.Permissions;
using Tnzi.Localization.Permissions;
using Tnzi.Notification.Permissions;
using Tnzi.Notification.Push.Permissions;
using Tnzi.Payment.Permissions;
using Tnzi.Payment.Billing.Permissions;
using Tnzi.Payment.Subscriptions.Permissions;
using Tnzi.Payment.Promotions.Permissions;
using Tnzi.Performance.Permissions;
using Tnzi.SignalR.Permissions;
using Tnzi.Storage.Permissions;
using Tnzi.System.Permissions;
using Tnzi.Template.Permissions;

namespace Tnzi.PermissionCatalogue.Tests;

/// <summary>
/// Ecosystem-level pact over the framework permission catalogue. Every module
/// declares its own codes in-module (docs/coding-standards/permissions.md);
/// this test aggregates ALL framework providers - exactly what a host loading
/// every module would seed - and locks the totals against drift. If a
/// front-end route adds a code without a matching module declaration, a
/// super-admin would stop seeing that menu and a normal user could never be
/// granted it; the count + key-code assertions make that kind of regression a
/// failing test instead of a silent gap.
/// </summary>
/// <remarks>
/// Module-loading gating is structural now: a host that does not load a
/// module never registers its provider, so its codes are never seeded. There
/// is no runtime module-set check left to test - the per-provider isolation
/// tests below cover the same guarantee.
/// </remarks>
public class PermissionCataloguePactTests
{
    /// <summary>Every framework permission provider, keyed by owner name for diagnostics.</summary>
    /// <summary>
    /// 全部权限 provider（模块短名 → 实例）。<see cref="PermissionProviderRegistrationTests"/>
    /// 拿它当"到底有哪些 provider"的单一真值源——否则那边只能靠扫程序集，而扫的范围
    /// 又恰好由它自己的清单决定，删一行等于连带把那个程序集移出扫描范围。
    /// </summary>
    internal static readonly IReadOnlyDictionary<string, IPermissionDefinitionProvider> AllProviders =
        new Dictionary<string, IPermissionDefinitionProvider>
        {
            ["Identity"] = new IdentityPermissions(),
            ["Identity.Organization"] = new IdentityOrganizationPermissions(),
            ["Identity.OpenIdConnect"] = new IdentityOpenIdConnectPermissions(),
            ["Authorization"] = new AuthorizationPermissions(),
            ["System"] = new SystemPermissions(),
            ["AspNetCore"] = new AspNetCorePermissions(),
            ["Hangfire"] = new HangfirePermissions(),
            ["Localization"] = new LocalizationPermissions(),
            ["Performance"] = new PerformancePermissions(),
            ["SignalR"] = new SignalRPermissions(),
            ["HealthChecks"] = new HealthChecksPermissions(),
            ["Feature"] = new FeaturePermissions(),
            ["Storage"] = new StoragePermissions(),
            ["Audit"] = new AuditPermissions(),
            ["Notification"] = new NotificationPermissions(),
            ["Notification.Push"] = new NotificationPushPermissions(),
            ["Chat"] = new ChatPermissions(),
            ["Payment"] = new PaymentPermissions(),
            ["Payment.Billing"] = new PaymentBillingPermissions(),
            ["Payment.Subscriptions"] = new PaymentSubscriptionsPermissions(),
            ["Payment.Promotions"] = new PaymentPromotionsPermissions(),
            ["Finance"] = new FinancePermissions(),
            ["Finance.Banking"] = new FinanceBankingPermissions(),
            ["Finance.Recurring"] = new FinanceRecurringPermissions(),
            ["Authorization.DataAuth"] = new AuthorizationDataAuthPermissions(),
            ["Finance.Offers"] = new FinanceOffersPermissions(),
            ["Finance.Payroll"] = new PayrollPermissions(),
            ["Template"] = new TemplatePermissions(),
            ["Signing"] = new SigningPermissions(),
            ["AI"] = new AIPermissions(),
            ["AI.Engine"] = new AIEnginePermissions(),
            ["AI.Mcp"] = new AIMcpPermissions(),
            ["AI.Skills"] = new AISkillsPermissions(),
            ["AI.Workflow"] = new AIWorkflowPermissions(),
            ["AI.Rag"] = new RagPermissions(),
            ["AI.Sandbox"] = new SandboxPermissions(),
            ["AI.Channels"] = new ChannelsPermissions(),
            ["AI.Cli"] = new CliPermissions(),
        };

    private static PermissionDefinitionContext BuildContext()
    {
        var context = new PermissionDefinitionContext();
        foreach (var provider in AllProviders.Values)
        {
            provider.Define(context);
        }
        return context;
    }

    [Fact]
    public void Aggregated_catalogue_declares_expected_codes_without_duplicates()
    {
        var context = BuildContext();
        var codes = context.Permissions.Values.Select(p => p.Name).ToList();

        // No duplicate permission codes.
        codes.Count.ShouldBe(codes.Distinct(StringComparer.OrdinalIgnoreCase).Count());

        // Locked counts - bump these deliberately when adding/removing codes so
        // an accidental drift (front-end route added without a backend code, or
        // vice versa) shows up as a failing test. 251 = the operation-level
        // catalogue: every managed surface declares .view plus the write
        // actions its admin endpoints actually expose (incl. the userFunction
        // direct-grant surface added 2026-07-10, the finance.reconciliation
        // bank-reconciliation surface added 2026-07-11, the
        // finance.revaluation view/execute pair added 2026-07-13, the
        // payroll group's 14 codes added with the Payroll sub-module 2026-07-13,
        // the 23 finance P3 output/ingestion codes added 2026-07-13:
        // bankAccount/bankFeed/receipt/partyBank crud (4 each), check
        // view/create/update (3), and eft view/create/update + download (4),
        // the finance.balanceSummary view/execute pair added 2026-07-13
        // with the account-period-balance summary surface, and chat.use
        // added 2026-07-14 as the chat group's deny-by-default use gate;
        // minus the ai.persona crud codes retired 2026-07-22 with the persona
        // pool, and the system.menu crud codes retired 2026-07-22 with the
        // Sys_Menu override layer; plus the ai.mcpServer view/update/delete
        // trio added 2026-07-23 when the MCP Server sub-module took ownership of
        // its admin surfaces (self-hosted server management, split off from the
        // ai.mcp external-client-registry codes it previously borrowed); plus
        // the finance.estimate and finance.purchaseOrder crud sets added
        // 2026-07-25 (8 codes) - quoting and ordering happen BEFORE anything is
        // an accounting fact, so the people who do them get their own codes
        // rather than the posting rights of finance.document.*.
        // 又加了 finance.bankRule crud（4 码，2026-07-25）——能改银行规则的人等于
        // 能决定钱自动记进哪个科目，与"能看流水、能确认匹配"不是一回事。
        // 再加 finance.attachment 与 finance.comment 各 view/create/delete
        // （6 码，2026-07-25）——能看单据不等于该看得到内部讨论。
        // 又加 payment.refund.create（1 码，2026-07-31）——客服代客发起退款，
        // 与"审批一笔已提交的退款申请"是两种不同的能力。
        // 再加电子签署 9 码（1 组，2026-07-31）——signing.view + template/request 各一套
        // crud。收件人签署面不在目录里：它是匿名的、凭一次性令牌进入，给客户和对家发
        // 账号才能签字等于让电子签比纸笔更麻烦。
        // 再加 audit.destruction 的 view/execute（2 码，2026-08-06）——查销毁证明是
        // 合规人员的日常，手动触发一轮销毁会永久删数据，两者必须分开授权。
        // 又加 audit.recordAccess.view（1 码，2026-08-07）——「谁看过这位举报人的材料」
        // 是本模块最敏感的视图，不该搭 audit.operation.view 的便车。
        // 再加外部 CLI agent 的 9 码（2026-08-08）：ai.cliRuntime crud+execute（4）、
        // ai.cliBinding crud（3）、ai.cliRun view/execute（2），全部 Technical，复用既有 ai 组。
        // ★ 它们不是新写的码 —— CliPermissions 自 2026-07-31 起就在 src 里、模块也一直
        //   正确注册着，只是从未进入本清单，于是整整一个模块的码既不计入总数锁，也不受
        //   「每个码只能有一个声明模块」约束。是 PermissionProviderInventoryTests 扫源码扫出来的。
        // 2026-08-19：双人授权 2 码（authorization.dualControl.view / .approve）。
        // 粗码控制「能不能用这个审批面」，服务层再按 {Operation}.approve 决定「能批哪些动作」——
        // 后者由应用自己声明，不进本目录。
        // 2026-09-02：推送设备注册表 2 码（notification.pushDevice view/delete）。
        // 只有这两个：注册与刷新是用户端动作（客户端拿到令牌自己上报），admin 没有代人
        // 注册设备的场景 —— 给了 create，写出来的行不对应任何一台真实设备，推送会一直
        // 失败而没人知道为什么。复用核心声明的 notification 组，故组数不变。
        // 2026-09-12：工具组权限 3 码（ai.tools.task / ai.tools.a2a 由 AIPermissions 声明，
        // ai.tools.sandbox 随 Tnzi.AI.Sandbox 走），全部 Technical，复用既有 ai 组。
        // 它们不是新的管理端点，而是 [AIToolGroup(RequiredPermissions)] 引用的码：此前框架自带的
        // 工具一个都没声明 RequiredPermissions，AgentResolver 的权限门控对内建工具整体空转，
        // 任何登录用户在聊天体里自填 toolGroups:["sandbox"] 就能拿到宿主上的 bash。
        // 2026-09-20：退订名单管理面 3 码（notification.optOut view/create/delete）。没有 update：
        // 一条退订记录的三元组就是它的身份，改了就是另一条；复用 notification 组，组数不变。
        // 2026-09-20：账号登录安全管理 1 码（user.security，Business，复用 identity 组）。
        // 管理端摘掉别人的第二因子 / 给别人设登录 IP 允许列表，与 user.update 分开授予：
        // 改电话号码的岗位不该顺带拥有「让谁的登录少一道验证」。读仍走 user.view。
        // 2026-10-26：计费账户 2 码（payment.account.view / payment.account.manage，复用 payment 组）。
        // 只在 Payment:BillingAccount:Scope = Installation / Tenant 下由服务层检查：几位管理者共同管一个客户账户。
        // 2026-10-28：OpenID Connect 提供方 6 码（identity.oidcClient 四件套 + identity.oidcGrant view/delete，
        // 复用 identity 组）。授权没有 create / update：授权由用户在登录或同意时产生，管理员没有代人同意的场景。
        // 2026-12-13：聊天使用权管理 2 码（chat.access.view / chat.access.update，复用 chat 组）。
        // 「哪些角色能用聊天」从聊天管理页直接开关 chat.use；写入同样过授权模块的委托护栏，
        // 与能看会话、能撤回消息（chat.session.*）是不同的岗位。
        codes.Count.ShouldBe(321);
        context.Groups.Count.ShouldBe(13);
    }

    [Fact]
    public void Every_code_is_declared_by_exactly_one_module()
    {
        // AddGroup/AddPermission are first-wins, which would silently mask a
        // duplicate code declared by two different modules. Run each provider
        // into its OWN context and assert pairwise disjoint code sets, so
        // ownership stays unambiguous ecosystem-wide.
        var owners = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, provider) in AllProviders)
        {
            var context = new PermissionDefinitionContext();
            provider.Define(context);
            foreach (var code in context.Permissions.Keys)
            {
                owners.TryGetValue(code, out var existing).ShouldBeFalse(
                    $"'{code}' is declared by both {existing} and {name} - a code must have exactly one owning module.");
                owners[code] = name;
            }
        }
    }

    [Fact]
    public void Shared_groups_are_declared_consistently_by_every_contributor()
    {
        // "system" / "ai" are shared groups: several modules declare them and
        // rely on AddGroup's first-wins idempotency. Every contributor must use
        // identical arguments, otherwise the effective display name / default
        // category would depend on module load order.
        var declarations = new Dictionary<string, List<(string Owner, PermissionGroupDefinition Group)>>();
        foreach (var (name, provider) in AllProviders)
        {
            var context = new PermissionDefinitionContext();
            provider.Define(context);
            foreach (var group in context.Groups.Values)
            {
                if (!declarations.TryGetValue(group.Name, out var list))
                {
                    declarations[group.Name] = list = new List<(string, PermissionGroupDefinition)>();
                }
                list.Add((name, group));
            }
        }

        foreach (var (groupName, list) in declarations.Where(d => d.Value.Count > 1))
        {
            var first = list[0].Group;
            foreach (var (owner, group) in list.Skip(1))
            {
                group.DisplayName.ShouldBe(first.DisplayName,
                    $"Group '{groupName}': {owner} declares a different DisplayName than {list[0].Owner}.");
                group.DefaultCategory.ShouldBe(first.DefaultCategory,
                    $"Group '{groupName}': {owner} declares a different DefaultCategory than {list[0].Owner}.");
                // Scope decides what a narrowed super-admin bypass reaches; contributors that
                // disagree would make it depend on which provider set it last.
                group.Scope.ShouldBe(first.Scope,
                    $"Group '{groupName}': {owner} declares a different Scope than {list[0].Owner}.");
            }
        }
    }

    [Fact]
    public void Providers_declare_only_their_own_groups()
    {
        // In-module declaration is the gating mechanism: a provider must not
        // smuggle in another module's group (that would re-create the old
        // centralised catalogue and seed codes for modules the host never
        // loaded). Representative check on the hub module itself.
        var context = new PermissionDefinitionContext();
        new AuthorizationPermissions().Define(context);

        context.Groups.Count.ShouldBe(1);
        context.Groups.ContainsKey("authorization").ShouldBeTrue();
        context.Permissions.ContainsKey("authorization.roleFunction.view").ShouldBeTrue();
        context.Permissions.ContainsKey("user.view").ShouldBeFalse();
        context.Permissions.ContainsKey("finance.account.view").ShouldBeFalse();
        context.Permissions.ContainsKey("ai.agent.view").ShouldBeFalse();
    }

    [Theory]
    // Baseline infrastructure must NOT be grantable matrix rows: clearing a
    // role would brick its members (no way to even self-query permissions,
    // no landing page). "Enter the admin area" is authentication + any
    // grant; the dashboard is permission-free by design.
    [InlineData("Admin.Manage")]
    [InlineData("dashboard.view")]
    public void Baseline_infrastructure_is_not_declared_as_grantable(string code)
    {
        var context = BuildContext();
        context.Permissions.ContainsKey(code).ShouldBeFalse(
            $"'{code}' is baseline infrastructure and must not appear in the grantable catalogue.");
    }

    [Theory]
    // Technical: system/ops surfaces - assignment UIs render a warning badge.
    [InlineData("tenant.view", PermissionCategory.Technical)]
    [InlineData("session.view", PermissionCategory.Technical)]
    // Security-audit monitoring under identity: same genre as accessLog.
    [InlineData("identity.loginLog.view", PermissionCategory.Technical)]
    [InlineData("identity.loginSecurity.view", PermissionCategory.Technical)]
    // Whole Authorization module is Technical - managing roles/permissions is a
    // security concern; the uniform badge tells operators these codes hand out
    // the authorization matrix itself.
    [InlineData("authorization.view", PermissionCategory.Technical)]
    [InlineData("authorization.functionModule.view", PermissionCategory.Technical)]
    [InlineData("authorization.permission.view", PermissionCategory.Technical)]
    [InlineData("authorization.roleFunction.view", PermissionCategory.Technical)]
    [InlineData("authorization.userFunction.view", PermissionCategory.Technical)]
    [InlineData("authorization.entityRole.view", PermissionCategory.Technical)]
    // Whole system group is Technical (group default): ops/infrastructure surfaces.
    [InlineData("system.view", PermissionCategory.Technical)]
    [InlineData("feature.view", PermissionCategory.Technical)]
    [InlineData("system.parameter.view", PermissionCategory.Technical)]
    [InlineData("system.appearance.view", PermissionCategory.Technical)]
    [InlineData("system.appearance.update", PermissionCategory.Technical)]
    [InlineData("system.accessLog.view", PermissionCategory.Technical)]
    [InlineData("system.scheduledJob.view", PermissionCategory.Technical)]
    [InlineData("system.diagnostics.view", PermissionCategory.Technical)]
    [InlineData("system.health.view", PermissionCategory.Technical)]
    [InlineData("system.localization.view", PermissionCategory.Technical)]
    [InlineData("system.log.view", PermissionCategory.Technical)]
    [InlineData("system.performance.view", PermissionCategory.Technical)]
    [InlineData("system.signalr.view", PermissionCategory.Technical)]
    // Request-level audit is technical monitoring (paths/status/duration).
    [InlineData("audit.log.view", PermissionCategory.Technical)]
    // AI engineering/ops surfaces: run monitors, DAG workflows, evaluations.
    [InlineData("ai.agentRun.view", PermissionCategory.Technical)]
    [InlineData("ai.agentRun.execute", PermissionCategory.Technical)]
    [InlineData("ai.workflow.view", PermissionCategory.Technical)]
    [InlineData("ai.workflow.execute", PermissionCategory.Technical)]
    [InlineData("ai.workflowRun.view", PermissionCategory.Technical)]
    [InlineData("ai.evaluation.view", PermissionCategory.Technical)]
    [InlineData("ai.evaluation.execute", PermissionCategory.Technical)]
    [InlineData("ai.provider.view", PermissionCategory.Technical)]
    [InlineData("ai.mcp.view", PermissionCategory.Technical)]
    [InlineData("ai.quota.view", PermissionCategory.Technical)]
    [InlineData("ai.channels.view", PermissionCategory.Technical)]
    [InlineData("ai.sandbox.view", PermissionCategory.Technical)]
    [InlineData("ai.permissions.view", PermissionCategory.Technical)]
    [InlineData("ai.sql.execute", PermissionCategory.Technical)]
    // Dictionaries share the /admin/settings endpoint (gated by
    // system.parameter.view); the code stays registered and keeps the
    // Technical badge alongside it.
    [InlineData("system.dictionary.view", PermissionCategory.Technical)]
    // Business spot checks: everyday business surfaces carry no badge.
    [InlineData("user.view", PermissionCategory.Business)]
    [InlineData("role.view", PermissionCategory.Business)]
    [InlineData("organization.view", PermissionCategory.Business)]
    [InlineData("storage.file.view", PermissionCategory.Business)]
    [InlineData("audit.view", PermissionCategory.Business)]
    [InlineData("audit.operation.view", PermissionCategory.Business)]
    [InlineData("notification.template.view", PermissionCategory.Business)]
    [InlineData("template.template.view", PermissionCategory.Business)]
    [InlineData("chat.session.view", PermissionCategory.Business)]
    [InlineData("finance.account.view", PermissionCategory.Business)]
    [InlineData("payroll.employee.view", PermissionCategory.Business)]
    [InlineData("payment.order.view", PermissionCategory.Business)]
    [InlineData("ai.agent.view", PermissionCategory.Business)]
    [InlineData("ai.thread.view", PermissionCategory.Business)]
    [InlineData("ai.usage.view", PermissionCategory.Business)]
    public void Catalogue_classifies_code_with_expected_category(string code, PermissionCategory expected)
    {
        var context = BuildContext();
        context.Permissions[code].Category.ShouldBe(expected);
    }

    [Fact]
    public void Technical_code_count_is_locked()
    {
        var context = BuildContext();
        var technical = context.Permissions.Values
            .Where(p => p.Category == PermissionCategory.Technical)
            .Select(p => p.Name)
            .ToList();

        // Deliberate-bump lock, same rationale as the total count: a code
        // silently flipping category erases the warning badge assignment UIs
        // rely on to flag ops/dangerous surfaces. 87 = the 2026-07-07 audit
        // sweep ("a business admin can't read it → Technical"): whole system
        // group (the global appearance snapshot + the diagnostics/signalr
        // execute actions), identity login logs/security, request-level audit
        // logs, AI run monitors / workflows / evaluations; plus the 2026-07-10
        // userFunction direct-grant pair (authorization group default
        // Technical). The system.menu crud codes were removed 2026-07-22 with
        // the Sys_Menu override layer; the ai.mcpServer view/update/delete trio
        // (self-hosted MCP server ops surface) was added 2026-07-23.
        // 2026-08-08：外部 CLI agent 的 9 码全部 Technical（「哪台机器能跑什么 CLI」是运维面
        // 不是业务面），90 → 99。它们自 2026-07-31 就存在，只是此前不在清单里。
        // 2026-08-19：双人授权 2 码随 authorization 组默认 Technical，99 → 101。
        // 2026-08-23：storage.chunk.view / storage.version.view 退役，101 → 99 ——
        // 它们坐在要求 storage.file.view 的类级门下面，表达不了任何更窄的访问，
        // 只能藏菜单而 API 照样通（把装饰当权限展示）。
        // 2026-09-12：工具组权限 3 码（ai.tools.task / a2a / sandbox）Technical，99 → 102 ——
        // 「谁能让模型起子 Agent / 打远端 agent / 在沙箱里跑 bash」是运维面的能力授权。
        // 2026-10-28：OpenID Connect 提供方 6 码全部 Technical，102 → 108 —— 登记客户端 = 让一个外部应用
        // 凭平台账号登录，撤销授权 = 让用户在那个应用里掉线，是信任边界的配置。
        technical.Count.ShouldBe(108);
    }

    [Theory]
    [InlineData("identity.view")]
    [InlineData("user.view")]
    [InlineData("role.view")]
    [InlineData("tenant.view")]
    [InlineData("authorization.roleFunction.view")]
    [InlineData("system.view")]
    [InlineData("feature.view")]
    [InlineData("storage.file.view")]
    [InlineData("audit.log.view")]
    [InlineData("notification.message.view")]
    [InlineData("chat.session.view")]
    [InlineData("payment.order.view")]
    [InlineData("finance.account.view")]
    [InlineData("finance.journal.view")]
    [InlineData("finance.report.view")]
    [InlineData("payroll.employee.view")]
    [InlineData("payroll.config.view")]
    [InlineData("payroll.run.view")]
    [InlineData("template.layout.view")]
    [InlineData("ai.agent.view")]
    [InlineData("ai.thread.view")]
    public void Catalogue_includes_admin_route_permission_code(string code)
    {
        var context = BuildContext();
        context.Permissions.ContainsKey(code).ShouldBeTrue(
            $"The aggregated catalogue must declare '{code}' (referenced by an admin route's meta.permission).");
    }

    [Theory]
    // Operation-level codes: CRUD triples for managed entities...
    [InlineData("user.create")]
    [InlineData("user.update")]
    [InlineData("user.delete")]
    [InlineData("role.delete")]
    [InlineData("finance.account.create")]
    [InlineData("finance.document.update")]
    [InlineData("notification.template.delete")]
    [InlineData("ai.agent.create")]
    // ...trigger-style operations get .execute...
    [InlineData("ai.agent.execute")]
    [InlineData("ai.workflow.execute")]
    [InlineData("ai.agentRun.execute")]
    [InlineData("system.scheduledJob.execute")]
    [InlineData("ai.evaluation.execute")]
    // ...payroll's run lifecycle rides .update; country-pack seeding is a
    // trigger with its own .execute (the only pack write surface).
    [InlineData("payroll.run.update")]
    [InlineData("payroll.pack.execute")]
    // ...and permission granting (role-scoped and user-direct) is the
    // dedicated assign action.
    [InlineData("authorization.roleFunction.assign")]
    [InlineData("authorization.userFunction.assign")]
    public void Catalogue_includes_operation_level_code(string code)
    {
        var context = BuildContext();
        context.Permissions.ContainsKey(code).ShouldBeTrue(
            $"The aggregated catalogue must declare the operation-level code '{code}'.");
    }

    [Theory]
    // Read-only surfaces must NOT grow phantom write codes: nobody could ever
    // exercise them and the matrix UI would render dead checkboxes.
    [InlineData("audit.log.create")]
    [InlineData("system.diagnostics.update")]
    [InlineData("system.performance.delete")]
    [InlineData("payment.statistics.create")]
    [InlineData("finance.report.update")]
    // Country packs are seed-only (.execute); crud codes would be dead rows.
    [InlineData("payroll.pack.create")]
    [InlineData("payroll.pack.delete")]
    [InlineData("ai.usage.delete")]
    [InlineData("dashboard.update")]
    // Sessions cannot be created by admins; roleFunction/userFunction use
    // .assign, not crud.
    [InlineData("session.create")]
    [InlineData("authorization.roleFunction.create")]
    [InlineData("authorization.roleFunction.update")]
    [InlineData("authorization.userFunction.create")]
    [InlineData("authorization.userFunction.update")]
    public void Catalogue_does_not_declare_write_codes_for_read_only_surfaces(string code)
    {
        var context = BuildContext();
        context.Permissions.ContainsKey(code).ShouldBeFalse(
            $"'{code}' must not exist - the surface exposes no such admin operation.");
    }

    [Fact]
    public void Every_admin_controller_referenced_code_is_declared_by_some_provider()
    {
        // 全框架不变量：admin 控制器 [ApiAuthorize] 引用的每个权限码都必须由某个
        // provider 声明，否则该门永远无人可被授予（端点恒 403）——三层 AND 门里
        // 编译器与写端点约定测试都不校验的一环。扫描集 = 全部 provider 所在程序集
        // （控制器与其权限声明同程序集）；对聚合目录校验，兼容合法的跨模块复用码
        // （如 receipts convert 复用 finance.document.create）。基类 Admin.Manage
        // 经 inherit:false 排除；运行时派生的动态码（{group}.settings.* 等）不经
        // 控制器 attribute 引用，不在扫描面。
        var declared = BuildContext().Permissions.Keys.ToHashSet(StringComparer.OrdinalIgnoreCase);

        // ★ 扫描面不能只取「拥有 provider 的程序集」。一个子模块完全可以有 admin 控制器
        // 却**不自带权限码** —— 它复用父模块已经声明的码（Tnzi.Storage.Workspace 就是这样：
        // 它的两个 admin 控制器用的是父模块 StoragePermissions 里的 storage.file.*）。
        // 按 provider 取程序集会让这类控制器**静默退出这道门**：测试照常绿，而那里
        // 以后写错一个码就会发布一个恒 403 的端点。所以再并上输出目录里所有带
        // admin 控制器的 Tnzi 程序集。
        var assemblies = AllProviders.Values
            .Select(p => p.GetType().Assembly)
            .Concat(LoadAdminControllerAssemblies())
            .Distinct()
            .ToList();

        var controllers = assemblies
            .SelectMany(a => a.SafeGetTypes())
            .Where(t => t is { IsClass: true, IsAbstract: false } && typeof(ApiAdminControllerBase).IsAssignableFrom(t))
            .OrderBy(t => t.FullName)
            .ToList();

        // 哨兵：扫描失效（基类搬家/程序集缺失）时显式失败而非空转全绿。
        controllers.Count.ShouldBeGreaterThanOrEqualTo(80);

        var violations = new List<string>();
        foreach (var controller in controllers)
        {
            var referenced = controller.GetCustomAttributes<ApiAuthorizeAttribute>(inherit: false)
                .Concat(controller.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                    .SelectMany(m => m.GetCustomAttributes<ApiAuthorizeAttribute>(inherit: false)))
                .Select(a => a.PermissionName)
                .Where(n => !string.IsNullOrWhiteSpace(n))
                .Distinct(StringComparer.OrdinalIgnoreCase);

            foreach (var code in referenced)
            {
                if (!declared.Contains(code!))
                    violations.Add($"{controller.Name} references '{code}' which no provider declares - the gate could never be granted (endpoint is permanently 403).");
            }
        }

        violations.ShouldBeEmpty(string.Join("\n", violations));
    }

    [Fact]
    public void Write_action_codes_inherit_their_surface_category()
    {
        var context = BuildContext();
        // Technical surfaces keep the badge on every action code...
        context.Permissions["tenant.create"].Category.ShouldBe(PermissionCategory.Technical);
        context.Permissions["system.parameter.update"].Category.ShouldBe(PermissionCategory.Technical);
        context.Permissions["ai.mcp.delete"].Category.ShouldBe(PermissionCategory.Technical);
        context.Permissions["authorization.roleFunction.assign"].Category.ShouldBe(PermissionCategory.Technical);
        // ...business surfaces stay unbadged.
        context.Permissions["user.create"].Category.ShouldBe(PermissionCategory.Business);
        context.Permissions["finance.journal.update"].Category.ShouldBe(PermissionCategory.Business);
    }

    /// <summary>
    /// 输出目录里所有含 admin 控制器的 <c>Tnzi*.dll</c>。
    /// </summary>
    /// <remarks>
    /// 与 <c>AdminWriteEndpointPermissionConventionTests.LoadFrameworkAssemblies</c> 同款做法：
    /// 按文件发现而不是按 provider 发现，这样「有控制器但没自带权限码」的子模块也在门内。
    /// </remarks>
    private static IReadOnlyList<Assembly> LoadAdminControllerAssemblies()
    {
        var result = new List<Assembly>();

        foreach (var dll in Directory.GetFiles(AppContext.BaseDirectory, "Tnzi*.dll"))
        {
            try
            {
                var assembly = Assembly.Load(AssemblyName.GetAssemblyName(dll));
                if (assembly.SafeGetTypes().Any(t =>
                        t is { IsClass: true, IsAbstract: false } && typeof(ApiAdminControllerBase).IsAssignableFrom(t)))
                {
                    result.Add(assembly);
                }
            }
            catch
            {
                // 非托管 / 加载不了的 DLL 跳过。
            }
        }

        return result;
    }


    /// <summary>
    /// The framework groups that belong to the customer organisation rather than to the
    /// platform operator. Under <c>Authorization:SuperAdminBypassScope = Platform</c> super
    /// admins need explicit grants for these; every other framework group stays platform.
    /// Changing this set changes what a vendor's operator account can see in every product
    /// that opted in, so it is locked here.
    /// </summary>
    private static readonly string[] ApplicationScopedFrameworkGroups = ["finance", "payroll", "signing"];

    [Fact]
    public void Framework_group_scopes_are_locked()
    {
        var registry = PermissionScopeRegistry.Build(AllProviders.Values);

        registry.GroupScopes
            .Where(g => g.Value == PermissionScope.Application)
            .Select(g => g.Key)
            .Order(StringComparer.Ordinal)
            .ShouldBe(ApplicationScopedFrameworkGroups);

        // Platform surfaces the operator must keep (users, roles, settings, audit, ops, billing back office).
        foreach (var group in new[] { "identity", "authorization", "system", "audit", "chat", "payment", "notification", "storage", "ai" })
        {
            registry.GetGroupScope(group).ShouldBe(PermissionScope.Platform, $"group '{group}'");
        }
    }

    [Fact]
    public void Every_finance_code_is_application_scoped_including_sub_modules()
    {
        // Banking / Offers / Recurring declare codes under the shared "finance" group without
        // declaring the group themselves; they must inherit its scope, not their assembly default.
        var registry = PermissionScopeRegistry.Build(AllProviders.Values);
        var context = BuildContext();
        var financeCodes = context.Permissions.Keys
            .Where(code => code.StartsWith("finance.", StringComparison.Ordinal) || code.StartsWith("payroll.", StringComparison.Ordinal))
            .ToList();

        financeCodes.Count.ShouldBeGreaterThan(50);
        financeCodes.Where(code => registry.GetScope(code) != PermissionScope.Application).ShouldBeEmpty();
    }
}
