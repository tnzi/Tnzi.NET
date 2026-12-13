namespace Tnzi.AI.Services;

/// <summary>
/// 线程消息上两种「不是对话内容」的标注怎样存与读：换了 CLI 的那一行（<see cref="AgentThreadMessage.HandoffJson"/>）与使用方留下的说明行
/// （<see cref="AgentThreadMessage.NoticesJson"/>）。
/// </summary>
/// <remarks>读不出来的存档按「没有」处理：一行说明读坏了，不该让整页消息读不出来。</remarks>
public static class ThreadMessageNotes
{
    /// <summary>读回换了 CLI 的那一行；没有或读不出来时为 null。</summary>
    public static CliHandoff? ReadHandoff(string? json) => Deserialize<CliHandoff>(json);

    /// <summary>读回说明行；没有或读不出来时为 null。</summary>
    public static List<ThreadMessageNotice>? ReadNotices(string? json)
        => Deserialize<List<ThreadMessageNotice>>(json) is { Count: > 0 } notices ? notices : null;

    /// <summary>存换了 CLI 的那一行；null 存 null。</summary>
    public static string? WriteHandoff(CliHandoff? handoff)
        => handoff is null ? null : JsonSerializer.Serialize(handoff, TnziJsonDefaults.Options);

    /// <summary>
    /// 把说明行接在已有的后面：去掉空白的、过长的截断、只留最近的 <see cref="ThreadMessageNotice.MaxPerMessage"/> 条。
    /// 一条都没有时返回原样（可能是 null）。
    /// </summary>
    public static string? AppendNotices(string? existingJson, IEnumerable<ThreadMessageNotice> added)
    {
        Check.NotNull(added);

        var cleaned = added
            .Where(n => !string.IsNullOrWhiteSpace(n.Text))
            .Select(n => n with
            {
                Text = n.Text.Trim().FitToLength(ThreadMessageNotice.MaxTextLength)!,
                Kind = string.IsNullOrWhiteSpace(n.Kind) ? null : n.Kind.Trim().FitToLength(64),
                At = n.At ?? DateTime.UtcNow
            })
            .ToList();
        if (cleaned.Count == 0)
        {
            return existingJson;
        }

        var all = (ReadNotices(existingJson) ?? []).Concat(cleaned).ToList();
        if (all.Count > ThreadMessageNotice.MaxPerMessage)
        {
            all = all.Skip(all.Count - ThreadMessageNotice.MaxPerMessage).ToList();
        }

        return JsonSerializer.Serialize(all, TnziJsonDefaults.Options);
    }

    private static T? Deserialize<T>(string? json) where T : class
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<T>(json, TnziJsonDefaults.Options);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
