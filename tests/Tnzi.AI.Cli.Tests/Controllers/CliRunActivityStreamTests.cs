using System.Reflection;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Tnzi.AI.Cli.Controllers;
using Tnzi.Security.Authorization;
using Tnzi.Security.Claims;

namespace Tnzi.AI.Cli.Tests.Controllers;

/// <summary>
/// 按用户的运行活动 SSE 端点：要登录、只推本人的运行、第一帧带纪元与起点序号、之后的序号逐条加一。
/// </summary>
public class CliRunActivityStreamTests
{
    private static readonly Guid Alice = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid Bob = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
    private static readonly TimeSpan TestTimeout = TimeSpan.FromSeconds(10);

    [Fact]
    public void TheEndpoint_IsBehindTheControllersPermission_AndNotAnonymous()
    {
        var controller = typeof(DefaultCliRunController);
        controller.GetCustomAttribute<ApiAuthorizeAttribute>().ShouldNotBeNull().PermissionName.ShouldBe("ai.agent.execute");

        var action = controller.GetMethod(nameof(DefaultCliRunController.Activity))!;
        action.GetCustomAttribute<AllowAnonymousAttribute>().ShouldBeNull();
        action.GetCustomAttribute<HttpGetAttribute>()!.Template.ShouldBe("activity");
    }

    [Fact]
    public async Task WithoutASignedInUser_ItAnswers401_AndSubscribesToNothing()
    {
        var feed = new ObservedFeed();
        var (controller, body) = NewController(userId: null);

        await controller.Activity(feed);

        controller.Response.StatusCode.ShouldBe(StatusCodes.Status401Unauthorized);
        body.Text.ShouldBeEmpty();
        feed.Subscribed.Task.IsCompleted.ShouldBeFalse();
    }

    [Fact]
    public async Task TheStream_OpensWithItsEpochAndStartingNumber_ThenCarriesOnlyTheUsersOwnRuns_NumberedOneByOne()
    {
        var feed = new ObservedFeed();
        var (controller, body) = NewController(Alice);
        using var stop = new CancellationTokenSource();

        // 订阅之前的活动不进这条流，但占了序号：第一帧要说出起点
        using (feed.Subscribe(Alice))
        {
            feed.Publish(Alice, CliRunActivityTypes.Started, Guid.NewGuid(), null);
            var streaming = controller.Activity(feed, stop.Token);
            await feed.Subscribed.Task.WaitAsync(TestTimeout);

            var aliceRun = Guid.NewGuid();
            var aliceThread = Guid.NewGuid();
            feed.Publish(Alice, CliRunActivityTypes.Waiting, aliceRun, aliceThread);
            feed.Publish(Bob, CliRunActivityTypes.Started, Guid.NewGuid(), null);
            feed.Publish(Alice, CliRunActivityTypes.Finished, aliceRun, aliceThread);

            await body.WaitForAsync(text => Frames(text).Count >= 3).WaitAsync(TestTimeout);
            await stop.CancelAsync();
            await streaming.WaitAsync(TestTimeout);

            controller.Response.ContentType.ShouldBe("text/event-stream");
            var frames = Frames(body.Text);
            var opened = frames[0];
            opened.GetProperty("type").GetString().ShouldBe(CliRunActivityTypes.Opened);
            opened.GetProperty("sequence").GetInt64().ShouldBe(1);
            var epoch = opened.GetProperty("epoch").GetString();
            epoch.ShouldNotBeNullOrWhiteSpace();

            var runs = frames.Skip(1).Take(2).ToList();
            runs.Select(f => f.GetProperty("type").GetString()).ShouldBe([CliRunActivityTypes.Waiting, CliRunActivityTypes.Finished]);
            runs.Select(f => f.GetProperty("sequence").GetInt64()).ShouldBe([2L, 3L]);
            runs.ShouldAllBe(f => f.GetProperty("epoch").GetString() == epoch);
            runs.ShouldAllBe(f => f.GetProperty("runId").GetGuid() == aliceRun && f.GetProperty("threadId").GetGuid() == aliceThread);
            frames.ShouldNotContain(f => f.GetProperty("type").GetString() == CliRunActivityTypes.Started, "Bob's run is not Alice's");
        }
    }

    private static (DefaultCliRunController Controller, CapturingStream Body) NewController(Guid? userId)
    {
        var currentUser = new Mock<ICurrentUser>();
        currentUser.SetupGet(u => u.Id).Returns(userId);
        currentUser.SetupGet(u => u.IsAuthenticated).Returns(userId is not null);

        var http = new DefaultHttpContext
        {
            RequestServices = new ServiceCollection().AddSingleton(currentUser.Object).BuildServiceProvider()
        };
        var body = new CapturingStream();
        http.Response.Body = body;
        http.Request.Headers.Accept = "text/event-stream";

        var controller = new DefaultCliRunController(Mock.Of<ICliAgentDispatcher>())
        {
            ControllerContext = new ControllerContext { HttpContext = http }
        };
        return (controller, body);
    }

    private static List<JsonElement> Frames(string text)
        => text.Split("\n\n", StringSplitOptions.RemoveEmptyEntries)
            .Where(block => block.StartsWith("data: {", StringComparison.Ordinal))
            .Select(block => JsonDocument.Parse(block["data: ".Length..]).RootElement.Clone())
            .ToList();

    /// <summary>The real feed, telling the test when the endpoint has subscribed.</summary>
    private sealed class ObservedFeed : ICliRunActivityFeed
    {
        private readonly CliRunActivityFeed _inner = new();
        private int _subscriptions;

        public TaskCompletionSource Subscribed { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public ICliRunActivitySubscription Subscribe(Guid userId)
        {
            var subscription = _inner.Subscribe(userId);

            // 第一个订阅是测试自己的（占住流，让序号有起点），第二个才是端点的
            if (Interlocked.Increment(ref _subscriptions) == 2)
            {
                Subscribed.TrySetResult();
            }

            return subscription;
        }

        public void Publish(Guid userId, string type, Guid runId, Guid? threadId) => _inner.Publish(userId, type, runId, threadId);
    }

    /// <summary>A response body the test can read while the endpoint is still writing to it.</summary>
    private sealed class CapturingStream : Stream
    {
        private readonly Lock _gate = new();
        private readonly StringBuilder _text = new();
        private readonly SemaphoreSlim _written = new(0);

        public string Text
        {
            get
            {
                lock (_gate)
                {
                    return _text.ToString();
                }
            }
        }

        public async Task WaitForAsync(Func<string, bool> condition)
        {
            while (!condition(Text))
            {
                await _written.WaitAsync();
            }
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            lock (_gate)
            {
                _text.Append(Encoding.UTF8.GetString(buffer, offset, count));
            }

            _written.Release();
        }

        public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        {
            Write(buffer, offset, count);
            return Task.CompletedTask;
        }

        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            Write(buffer.ToArray(), 0, buffer.Length);
            return ValueTask.CompletedTask;
        }

        public override void Flush()
        {
        }

        public override Task FlushAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public override bool CanRead => false;

        public override bool CanSeek => false;

        public override bool CanWrite => true;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();
    }
}
