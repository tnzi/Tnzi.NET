namespace Tnzi.AI.Engine.Permissions;

/// <summary>
/// Operation-level permission codes for the built-in agent engine's admin surfaces and its sensitive tool groups.
/// </summary>
/// <remarks>
/// Declared in-module like the AI core's codes (<see cref="AIPermissions"/>): a host that does not load the engine never
/// seeds them. Codes are word-for-word identical to the admin routes' <c>meta.permission</c> values.
/// </remarks>
public class AIEnginePermissions : IPermissionDefinitionProvider
{
    public void Define(IPermissionDefinitionContext context)
    {
        // Shared "ai" group - AddGroup is idempotent (first wins), declared with the same arguments as the core's.
        context.AddGroup("ai", "AI");
        // Run monitoring exposes execution traces / tool calls / kill-and-
        // send-input control signals - an ops surface, not a business one.
        context.AddPermission("ai.agentRun.view", "View Agent Runs", parentName: "ai", category: PermissionCategory.Technical);
        context.AddPermission("ai.agentRun.execute", "Control Agent Runs", parentName: "ai", category: PermissionCategory.Technical);
        // The runtime registry of external MCP servers the engine's agents use.
        context.AddCrudPermissions("ai.mcp", "MCP Servers", parentName: "ai", category: PermissionCategory.Technical);
        context.AddPermission("ai.mcp.execute", "Test MCP Servers", parentName: "ai", category: PermissionCategory.Technical);
        // Evaluations are prompt/quality-engineering benchmarks - Technical.
        context.AddCrudPermissions("ai.evaluation", "Evaluations", parentName: "ai", category: PermissionCategory.Technical, actions: CrudActions.View | CrudActions.Delete);
        context.AddPermission("ai.evaluation.execute", "Run Evaluations", parentName: "ai", category: PermissionCategory.Technical);
        context.AddCrudPermissions("ai.permissions", "AI Permissions", parentName: "ai", category: PermissionCategory.Technical);
        context.AddPermission("ai.sql.execute", "Execute AI SQL Queries", parentName: "ai", category: PermissionCategory.Technical);
        // 工具组权限码：敏感的框架内建工具组按 [AIToolGroup(RequiredPermissions)] 声明门控，
        // AgentResolver 按请求身份检查；没有这些码，RequiredPermissions 门控对框架自带的每个工具都是空转。
        // ai.tools.sandbox 由 Tnzi.AI.Sandbox 自己的 provider 声明（码随模块走）。
        context.AddPermission(AIToolPermissions.Task, "Use Sub-Agent Tools", parentName: "ai", category: PermissionCategory.Technical);
        context.AddPermission(AIToolPermissions.A2A, "Use Agent-to-Agent Tools", parentName: "ai", category: PermissionCategory.Technical);
    }
}
