using System.Text.Json.Nodes;

namespace Tnzi.AI.Mcp.Server;

/// <summary>
/// 从 <c>tools/call</c> 请求的 <c>_meta</c> 读出客户端给这次调用的 id（模型那一侧的 tool_use id）。
/// </summary>
/// <remarks>
/// MCP 协议本身没有调用 id 字段，客户端各自把它放进 <c>_meta</c>，键名由客户端定。
/// 认得的键见 <see cref="KnownKeys"/>；都没有、或值不是非空字符串时为 null。
/// </remarks>
public static class McpToolCallIds
{
    /// <summary>Claude Code 放 tool_use id 的键（值形如 <c>toolu_…</c>）。</summary>
    public const string ClaudeCodeToolUseIdKey = "claudecode/toolUseId";

    /// <summary>按顺序查找的 <c>_meta</c> 键。</summary>
    public static IReadOnlyList<string> KnownKeys { get; } = [ClaudeCodeToolUseIdKey];

    /// <summary>读出调用 id；请求没有带时为 null。</summary>
    public static string? FromMeta(JsonObject? meta)
    {
        if (meta is null)
        {
            return null;
        }

        foreach (var key in KnownKeys)
        {
            if (meta[key] is JsonValue value
                && value.TryGetValue<string>(out var id)
                && !string.IsNullOrWhiteSpace(id))
            {
                return id;
            }
        }

        return null;
    }
}
