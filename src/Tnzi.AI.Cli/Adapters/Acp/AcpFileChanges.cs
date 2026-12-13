using Tnzi.AI.Engine;

namespace Tnzi.AI.Cli.Adapters;

/// <summary>
/// ACP 的两种结构化内容：工具调用内容里的 <c>diff</c> 块（改了哪个文件，改前改后的文本）与 <c>plan</c> 更新（任务清单）。
/// </summary>
internal static class AcpFileChanges
{
    /// <summary>ACP 计划投影成的工具调用名：与 claude 的任务清单工具同名，界面只认一种。</summary>
    public const string TodoToolName = "TodoWrite";

    /// <summary>
    /// 一次 <c>tool_call_update</c> 的 <c>content</c> 里的 <c>diff</c> 块（<c>path</c>、<c>oldText</c>、<c>newText</c>）；没有时为 null。
    /// <c>oldText</c> 缺省或为 null 是新建文件。
    /// </summary>
    public static IReadOnlyList<ToolFileChange>? Read(JsonElement payload)
    {
        if (!payload.TryGetProperty("content", out var content) || content.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        var changes = new List<ToolFileChange>();
        foreach (var item in content.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object
                || ReadString(item, "type") != "diff"
                || ReadString(item, "path") is not { Length: > 0 } path)
            {
                continue;
            }

            var oldText = ReadString(item, "oldText");
            changes.Add(new ToolFileChange
            {
                Path = path,
                Kind = oldText is null ? "create" : "update",
                OldText = oldText ?? string.Empty,
                NewText = ReadString(item, "newText") ?? string.Empty
            });
        }

        return changes.Count == 0 ? null : ToolFileChange.Cap(changes);
    }

    /// <summary>
    /// 一份 <c>plan</c> 更新（<c>entries</c>：<c>content</c> / <c>priority</c> / <c>status</c>）写成任务清单工具的入参
    /// <c>{ todos: [{ content, status }] }</c>；不是计划时为 null。空清单照样给出：它说清单清空了。
    /// </summary>
    public static IReadOnlyDictionary<string, object?>? ReadPlan(JsonElement payload)
    {
        if (!payload.TryGetProperty("entries", out var entries) || entries.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        var todos = entries.EnumerateArray()
            .Where(entry => entry.ValueKind == JsonValueKind.Object && ReadString(entry, "content") is { Length: > 0 })
            .Select(entry => (object?)new Dictionary<string, object?>
            {
                ["content"] = ReadString(entry, "content"),
                ["status"] = ReadString(entry, "status") ?? "pending"
            })
            .ToList();
        return new Dictionary<string, object?> { ["todos"] = todos };
    }

    private static string? ReadString(JsonElement element, string name)
        => element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
