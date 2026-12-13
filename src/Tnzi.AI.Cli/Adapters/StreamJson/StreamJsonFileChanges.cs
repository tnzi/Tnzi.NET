using Tnzi.AI.Engine;

namespace Tnzi.AI.Cli.Adapters;

/// <summary>
/// 读 claude 工具结果帧上的 <c>tool_use_result</c>：文件工具改了哪个文件、哪几段（<c>structuredPatch</c>，带真实行号）。
/// </summary>
/// <remarks>
/// 只留改动段，不留 <c>originalFile</c>（改之前的整份文件，可能很大）。新建文件（<c>type</c> 为 <c>create</c>）
/// 的 <c>structuredPatch</c> 是空的，整份内容写成一段从第 1 行起的新增。读不出路径或没有改动的结果给 null。
/// </remarks>
internal static class StreamJsonFileChanges
{
    public static IReadOnlyList<ToolFileChange>? Read(JsonElement? toolUseResult)
    {
        if (toolUseResult is not { ValueKind: JsonValueKind.Object } result
            || ReadString(result, "filePath") is not { Length: > 0 } path)
        {
            return null;
        }

        var kind = ReadString(result, "type") is "create" ? "create" : "update";
        var hunks = ReadHunks(result);
        if (hunks.Count == 0 && kind == "create" && ReadString(result, "content") is { } content)
        {
            var lines = SplitLines(content);
            hunks.Add(new ToolFileHunk
            {
                OldStart = 0, OldLines = 0, NewStart = 1, NewLines = lines.Count,
                Lines = lines.Select(line => "+" + line).ToList()
            });
        }

        if (hunks.Count == 0)
        {
            return null;
        }

        return ToolFileChange.Cap([new ToolFileChange { Path = path, Kind = kind, Hunks = hunks }]);
    }

    private static List<ToolFileHunk> ReadHunks(JsonElement result)
    {
        var hunks = new List<ToolFileHunk>();
        if (!result.TryGetProperty("structuredPatch", out var patch) || patch.ValueKind != JsonValueKind.Array)
        {
            return hunks;
        }

        foreach (var item in patch.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object
                || !item.TryGetProperty("lines", out var lines) || lines.ValueKind != JsonValueKind.Array)
            {
                continue;
            }

            hunks.Add(new ToolFileHunk
            {
                OldStart = ReadInt(item, "oldStart"),
                OldLines = ReadInt(item, "oldLines"),
                NewStart = ReadInt(item, "newStart"),
                NewLines = ReadInt(item, "newLines"),
                Lines = lines.EnumerateArray()
                    .Where(line => line.ValueKind == JsonValueKind.String)
                    .Select(line => line.GetString() ?? string.Empty)
                    .ToList()
            });
        }

        return hunks;
    }

    private static List<string> SplitLines(string content)
    {
        var lines = content.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n').ToList();
        if (lines.Count > 1 && lines[^1].Length == 0)
        {
            lines.RemoveAt(lines.Count - 1);
        }

        return lines;
    }

    private static string? ReadString(JsonElement element, string name)
        => element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static int ReadInt(JsonElement element, string name)
        => element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number)
            ? number
            : 0;
}
