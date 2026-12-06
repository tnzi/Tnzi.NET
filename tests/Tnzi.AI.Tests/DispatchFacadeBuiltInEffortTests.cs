using Tnzi.Exceptions;

namespace Tnzi.AI.Tests;

/// <summary>
/// A built-in agent's turn with a reasoning effort the built-in engine cannot honour: the chat entry validated it against
/// the model list (which may list values only an external CLI knows, such as <c>xhigh</c>), and the facade, the first
/// place that knows the agent runs on the built-in engine, refuses it instead of running at the agent's own setting.
/// </summary>
public class DispatchFacadeBuiltInEffortTests
{
    [Theory]
    [InlineData("xhigh")]
    [InlineData("on")]
    public async Task RunAsync_AnEffortTheEngineCannotHonour_IsRefusedWith403_AndNothingRuns(string effort)
    {
        var runtime = new Mock<IAgentRuntime>(MockBehavior.Strict);
        var facade = CreateFacade(runtime.Object);

        var refused = await Should.ThrowAsync<BusinessException>(() =>
            facade.RunAsync(new AgentRunRequest { AgentId = Guid.NewGuid(), UserMessage = "hi", Effort = effort }));

        refused.HttpStatusCode.ShouldBe(403);
        refused.Code.ShouldBe(ErrorCodes.EffortNotAllowed);
        refused.Message.ShouldContain(effort);
    }

    [Fact]
    public async Task RunStreamingAsync_AnEffortTheEngineCannotHonour_IsRefusedBeforeTheFirstChunk()
    {
        var facade = CreateFacade(new Mock<IAgentRuntime>(MockBehavior.Strict).Object);

        var refused = await Should.ThrowAsync<BusinessException>(async () =>
        {
            await foreach (var _ in facade.RunStreamingAsync(new AgentRunRequest { AgentId = Guid.NewGuid(), UserMessage = "hi", Effort = "xhigh" }))
            {
            }
        });

        refused.Code.ShouldBe(ErrorCodes.EffortNotAllowed);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("HIGH")]
    [InlineData("none")]
    public async Task RunAsync_ABuiltInEffortOrNone_Runs(string? effort)
    {
        var runtime = new Mock<IAgentRuntime>();
        runtime.Setup(r => r.RunAsync(It.IsAny<AgentRunRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AgentRunResult { Status = AgentRunStatus.Completed, Response = "ok" });
        var facade = CreateFacade(runtime.Object);

        var result = await facade.RunAsync(new AgentRunRequest
        {
            AgentId = Guid.NewGuid(), UserMessage = "hi", Effort = effort, ReasoningEffort = ChatModelEfforts.ToBuiltIn(effort)
        });

        result.Response.ShouldBe("ok");
    }

    private static AgentDispatchFacade CreateFacade(IAgentRuntime runtime)
    {
        var bindings = new Mock<ICliAgentBindingService>();
        bindings.Setup(b => b.GetByAgentIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync((CliAgentBindingDto?)null);

        return new AgentDispatchFacade(
            runtime,
            bindings.Object,
            Mock.Of<ICliAgentDispatcher>(),
            new ServiceCollection().BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(),
            NullLogger<AgentDispatchFacade>.Instance);
    }
}
