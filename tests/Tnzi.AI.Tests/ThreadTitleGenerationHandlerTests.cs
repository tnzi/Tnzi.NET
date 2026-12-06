namespace Tnzi.AI.Tests;

public class ThreadTitleGenerationHandlerTests
{
    /// <summary>
    /// The AI title is requested the moment the first message is accepted, while the reply is still being written.
    /// A synchronous handler would make the publisher (the turn itself) wait for a second model call before it can
    /// even start answering; as a background handler the turn and the title run side by side.
    /// </summary>
    [Fact]
    public void Handler_RunsInTheBackground()
    {
        var metadata = EventHandlerInvoker.GetMetadata(typeof(ThreadTitleGenerationHandler), typeof(ThreadTitleRequestedEvent));

        metadata.IsBackground.ShouldBeTrue();
    }

    [Fact]
    public async Task HandleAsync_GeneratesTheTitle()
    {
        var titles = new Mock<IThreadTitleService>();
        var handler = new ThreadTitleGenerationHandler(titles.Object);
        var @event = new ThreadTitleRequestedEvent { ThreadId = Guid.NewGuid(), UserMessage = "plan a trip" };

        await handler.HandleAsync(@event);

        titles.Verify(t => t.GenerateAsync(@event, It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>
    /// The bus builds a background handler in a scope of its own, so the title service the handler is given is not the
    /// one of the request that published the event (whose change tracker the reply is still writing through).
    /// </summary>
    [Fact]
    public async Task PublishedThroughTheBus_RunsWithATitleServiceFromAFreshScope()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddScoped<IThreadTitleService, ScopeRecordingTitleService>();
        services.AddScoped<IEventHandler<ThreadTitleRequestedEvent>, ThreadTitleGenerationHandler>();
        services.AddSingleton<LocalEventBus>();
        await using var provider = services.BuildServiceProvider();
        var bus = provider.GetRequiredService<LocalEventBus>();

        await using var publisherScope = provider.CreateAsyncScope();
        var publisherTitles = (ScopeRecordingTitleService)publisherScope.ServiceProvider.GetRequiredService<IThreadTitleService>();
        ScopeRecordingTitleService.Generated = new TaskCompletionSource<ScopeRecordingTitleService>(TaskCreationOptions.RunContinuationsAsynchronously);

        await bus.PublishAsync(new ThreadTitleRequestedEvent { ThreadId = Guid.NewGuid(), UserMessage = "x" });

        var used = await ScopeRecordingTitleService.Generated.Task.WaitAsync(TimeSpan.FromSeconds(10));
        used.ShouldNotBeSameAs(publisherTitles);
    }

    private sealed class ScopeRecordingTitleService : IThreadTitleService
    {
        public static TaskCompletionSource<ScopeRecordingTitleService> Generated { get; set; } = new();

        public Task StartAsync(ThreadTitleRequest request, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task<bool> GenerateAsync(ThreadTitleRequestedEvent request, CancellationToken cancellationToken = default)
        {
            Generated.TrySetResult(this);
            return Task.FromResult(true);
        }
    }

    /// <summary>
    /// A failed write is left to the bus (retry, dead letter): swallowing it here would turn every storage failure
    /// into a thread that silently keeps its fallback title.
    /// </summary>
    [Fact]
    public async Task HandleAsync_WriteFailure_Propagates()
    {
        var titles = new Mock<IThreadTitleService>();
        titles.Setup(t => t.GenerateAsync(It.IsAny<ThreadTitleRequestedEvent>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("database down"));
        var handler = new ThreadTitleGenerationHandler(titles.Object);

        await Should.ThrowAsync<InvalidOperationException>(
            () => handler.HandleAsync(new ThreadTitleRequestedEvent { ThreadId = Guid.NewGuid(), UserMessage = "x" }));
    }
}
