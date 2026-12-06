using Tnzi.AI.Controllers.Admin;
using Tnzi.AI.Tools.Models;

namespace Tnzi.AI.Tests.Controllers;

/// <summary>
/// The endpoints of the agent admin controller that the built-in agent engine implements (validate, health, tool groups):
/// they live on the core controller and answer 501 with <c>AI_ENGINE_NOT_LOADED</c> when the engine is not composed.
/// </summary>
public class DefaultAgentAdminControllerEngineEndpointTests
{
    private readonly Mock<IAgentService> _agentService = new();

    [Fact]
    public async Task Validate_WithoutEngine_Returns501()
    {
        var controller = new DefaultAgentAdminController(_agentService.Object);

        var result = await controller.Validate(Guid.NewGuid());

        result.Code.ShouldBe(501);
        result.ErrorCode.ShouldBe(ErrorCodes.AgentEngineNotLoaded);
        result.Message.ShouldNotBeNull().ShouldContain("Tnzi.AI.Engine");
    }

    [Fact]
    public async Task Health_WithoutEngine_Returns501()
    {
        var controller = new DefaultAgentAdminController(_agentService.Object);

        var result = await controller.GetHealth();

        result.Code.ShouldBe(501);
        result.ErrorCode.ShouldBe(ErrorCodes.AgentEngineNotLoaded);
    }

    [Fact]
    public void ToolGroups_WithoutEngine_Returns501()
    {
        var controller = new DefaultAgentAdminController(_agentService.Object);

        var result = controller.GetToolGroups();

        result.Code.ShouldBe(501);
        result.ErrorCode.ShouldBe(ErrorCodes.AgentEngineNotLoaded);
    }

    [Fact]
    public async Task Validate_WithEngine_ReturnsServiceResult()
    {
        var agentId = Guid.NewGuid();
        var validation = new Mock<IAgentValidationService>();
        validation.Setup(v => v.ValidateAsync(agentId))
            .ReturnsAsync(Result<AgentValidationResultDto>.Success(new AgentValidationResultDto { AgentId = agentId, IsValid = true }));
        var controller = new DefaultAgentAdminController(_agentService.Object, validation.Object);

        var result = await controller.Validate(agentId);

        result.Succeeded.ShouldBeTrue();
        result.Data!.AgentId.ShouldBe(agentId);
    }

    [Fact]
    public async Task Health_WithEngine_ReturnsServiceResult()
    {
        var validation = new Mock<IAgentValidationService>();
        validation.Setup(v => v.GetHealthSummaryAsync())
            .ReturnsAsync(Result<AgentHealthSummaryDto>.Success(new AgentHealthSummaryDto { TotalAgents = 3, HealthyAgents = 3 }));
        var controller = new DefaultAgentAdminController(_agentService.Object, validation.Object);

        var result = await controller.GetHealth();

        result.Succeeded.ShouldBeTrue();
        result.Data!.TotalAgents.ShouldBe(3);
    }

    [Fact]
    public void ToolGroups_WithEngine_ListsGroupsAndToolsInNameOrder()
    {
        var registry = new ToolRegistry(NullLogger<ToolRegistry>.Instance);
        registry.Register(new ToolDefinition { Name = "write_file", GroupName = "fs" });
        registry.Register(new ToolDefinition { Name = "read_file", GroupName = "fs" });
        registry.Register(new ToolDefinition { Name = "search", GroupName = "Web" });
        var controller = new DefaultAgentAdminController(_agentService.Object, toolRegistry: registry);

        var result = controller.GetToolGroups();

        result.Succeeded.ShouldBeTrue();
        result.Data!.Select(g => g.Name).ShouldBe(["fs", "Web"]);
        result.Data![0].ToolCount.ShouldBe(2);
        result.Data![0].ToolNames.ShouldBe(["read_file", "write_file"]);
    }
}
