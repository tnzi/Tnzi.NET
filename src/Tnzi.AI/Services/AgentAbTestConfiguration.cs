namespace Tnzi.AI.Services;

/// <summary>
/// The A/B test settings an agent keeps in its <c>Configuration</c> JSON (under <c>abTest</c>): written by
/// <see cref="IAgentService"/> when an administrator configures a test, read by the built-in engine's version router.
/// </summary>
public static class AgentAbTestConfiguration
{
    /// <summary>
    /// 从 Agent.Configuration JSON 中提取 A/B 测试配置
    /// </summary>
    public static AbTestConfig? Extract(string? configuration)
    {
        if (string.IsNullOrWhiteSpace(configuration))
            return null;

        try
        {
            var wrapper = JsonSerializer.Deserialize<AbTestConfigWrapper>(configuration);
            return wrapper?.AbTest;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// 将 A/B 测试配置合并写入 Agent.Configuration JSON
    /// </summary>
    public static string Merge(string? existingConfiguration, AbTestConfig? abTestConfig)
    {
        JsonElement existingRoot = default;
        if (!string.IsNullOrWhiteSpace(existingConfiguration))
        {
            try
            {
                existingRoot = JsonSerializer.Deserialize<JsonElement>(existingConfiguration);
            }
            catch (JsonException)
            {
                // 无法解析现有 JSON，从头开始
            }
        }

        var dict = new Dictionary<string, JsonElement>();

        // 保留现有字段（排除 abTest）
        if (existingRoot.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in existingRoot.EnumerateObject())
            {
                if (!string.Equals(property.Name, "abTest", StringComparison.OrdinalIgnoreCase))
                {
                    dict[property.Name] = property.Value.Clone();
                }
            }
        }

        // 添加或移除 abTest 配置
        if (abTestConfig != null)
        {
            var abTestJson = JsonSerializer.SerializeToElement(abTestConfig);
            dict["abTest"] = abTestJson;
        }

        return dict.Count == 0 ? "{}" : JsonSerializer.Serialize(dict);
    }
}
