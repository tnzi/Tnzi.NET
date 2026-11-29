namespace Tnzi.AI.Cli.Tests.Boot;

/// <summary>
/// Definitions the built-in engine and the external CLI path share live in the AI core, so an application with the core
/// and the CLI alone can use them. This test project does not reference <c>Tnzi.AI.Engine</c>: moving one of them into the
/// engine fails to compile here.
/// </summary>
public class SharedToolDefinitionsTests
{
    [Fact]
    public void TheShowWidgetDefinition_IsTheCores()
    {
        var type = typeof(Tnzi.AI.Tools.WidgetToolDefinition);

        type.Assembly.GetName().Name.ShouldBe("Tnzi.AI");
        type.Namespace.ShouldBe("Tnzi.AI.Tools");
    }

    [Fact]
    public void AnMcpServerForCliAgents_CanDeclareAndCheckTheShowWidgetTool()
    {
        using var schema = JsonDocument.Parse(Tnzi.AI.Tools.WidgetToolDefinition.InputSchemaJson);
        schema.RootElement.GetProperty("properties").TryGetProperty(Tnzi.AI.Tools.WidgetToolDefinition.HtmlParameter, out _)
            .ShouldBeTrue();

        using var call = JsonDocument.Parse("""{"title":"Usage","html":"<p>x</p>"}""");
        Tnzi.AI.Tools.WidgetToolDefinition.Validate(call.RootElement).ShouldBeNull();
    }
}
