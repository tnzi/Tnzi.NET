using System.Text.Json.Nodes;
using Tnzi.AI.Mcp.Server;

namespace Tnzi.AI.Tests.Mcp;

public class McpToolCallIdsTests
{
    [Fact]
    public void FromMeta_ReadsClaudeCodesToolUseId()
    {
        var meta = new JsonObject { ["claudecode/toolUseId"] = "toolu_01XyZ", ["other"] = 1 };

        McpToolCallIds.FromMeta(meta).ShouldBe("toolu_01XyZ");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("{}")]
    [InlineData("""{"claudecode/toolUseId":""}""")]
    [InlineData("""{"claudecode/toolUseId":"   "}""")]
    [InlineData("""{"claudecode/toolUseId":42}""")]
    [InlineData("""{"claudecode/toolUseId":{"id":"toolu_1"}}""")]
    public void FromMeta_WithoutAUsableId_IsNull(string? json)
    {
        var meta = json is null ? null : JsonNode.Parse(json)!.AsObject();

        McpToolCallIds.FromMeta(meta).ShouldBeNull();
    }
}
