using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Tnzi.AI.Controllers;
using Tnzi.Exceptions;

namespace Tnzi.AI.Tests.Controllers;

/// <summary>
/// The endpoints a chat client uses around a turn that outlives its request (find the run, cancel it), and to show a
/// conversation (page messages back, read an attachment).
/// </summary>
public class ChatRunAndAttachmentEndpointTests
{
    private readonly Guid _userId = Guid.NewGuid();

    [Fact]
    public async Task ActiveRuns_AreAskedForAsTheSignedInUser()
    {
        var chat = new Mock<IChatService>();
        var threadId = Guid.NewGuid();
        chat.Setup(s => s.GetActiveRunsAsync(threadId, _userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<List<ChatRunDto>>.Success([new ChatRunDto { RunId = Guid.NewGuid() }]));
        var controller = WithUser(new DefaultChatController(chat.Object));

        var result = await controller.GetActiveRuns(threadId);

        result.Succeeded.ShouldBeTrue();
        result.Data!.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task PendingPermissions_AreAskedForAsTheSignedInUser_ByThreadOrByRun()
    {
        var chat = new Mock<IChatService>();
        var threadId = Guid.NewGuid();
        var runId = Guid.NewGuid();
        var waiting = new ChatPermissionRequestDto { RunId = runId, RequestId = Guid.NewGuid(), Kind = CliInteractionKinds.Plan };
        chat.Setup(s => s.GetPendingPermissionsAsync(threadId, _userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<List<ChatPermissionRequestDto>>.Success([waiting]));
        chat.Setup(s => s.GetRunPendingPermissionsAsync(runId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<List<ChatPermissionRequestDto>>.Success([waiting]));
        var controller = WithUser(new DefaultChatController(chat.Object));

        (await controller.GetPendingPermissions(threadId)).Data!.ShouldHaveSingleItem().Kind.ShouldBe(CliInteractionKinds.Plan);
        (await controller.GetRunPendingPermissions(runId)).Data!.ShouldHaveSingleItem().RunId.ShouldBe(runId);
    }

    [Fact]
    public async Task CancelRun_CancelsOnTheServer()
    {
        var chat = new Mock<IChatService>();
        var runId = Guid.NewGuid();
        chat.Setup(s => s.CancelRunAsync(runId, It.IsAny<CancellationToken>())).ReturnsAsync(Result.Success());
        var controller = WithUser(new DefaultChatController(chat.Object));

        (await controller.CancelRun(runId)).Succeeded.ShouldBeTrue();
        chat.Verify(s => s.CancelRunAsync(runId, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Rewind_GoesBackAsTheSignedInUser_AndAnswersWhatWasTakenOut()
    {
        var threadId = Guid.NewGuid();
        var messageId = Guid.NewGuid();
        var runId = Guid.NewGuid();
        var rewind = new Mock<IChatThreadRewind>();
        rewind.Setup(r => r.RewindAsync(_userId, threadId, messageId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<RewindThreadResultDto>.Success(new RewindThreadResultDto
            {
                ThreadId = threadId, MessageId = messageId, Text = "again", DroppedRunIds = [runId]
            }));
        var controller = WithUser(new DefaultChatController(Mock.Of<IChatService>(), rewindService: rewind.Object));

        var result = await controller.RewindThread(threadId, new RewindThreadRequestDto { MessageId = messageId });

        result.Data!.Text.ShouldBe("again");
        result.Data.DroppedRunIds.ShouldBe([runId]);
    }

    [Fact]
    public async Task Rewind_PassesTheRefusalThrough()
    {
        var rewind = new Mock<IChatThreadRewind>();
        rewind.Setup(r => r.RewindAsync(_userId, It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<RewindThreadResultDto>.Failure("busy", 409, ErrorCodes.ThreadBusy));
        var controller = WithUser(new DefaultChatController(Mock.Of<IChatService>(), rewindService: rewind.Object));

        var result = await controller.RewindThread(Guid.NewGuid(), new RewindThreadRequestDto { MessageId = Guid.NewGuid() });

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(409);
    }

    [Fact]
    public async Task Fork_ForksAsTheSignedInUser()
    {
        var threadId = Guid.NewGuid();
        var answerId = Guid.NewGuid();
        var fork = new Mock<IChatThreadFork>();
        var forked = new ForkThreadResultDto { ThreadId = Guid.NewGuid(), SourceThreadId = threadId, SourceMessageId = answerId };
        fork.Setup(f => f.ForkAsync(_userId, threadId, answerId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<ForkThreadResultDto>.Success(forked));
        var controller = WithUser(new DefaultChatController(Mock.Of<IChatService>(), forkService: fork.Object));

        (await controller.ForkThread(threadId, new ForkThreadRequestDto { ThroughMessageId = answerId })).Data!.ThreadId.ShouldBe(forked.ThreadId);
    }

    [Fact]
    public async Task RewindAndFork_Answer501_WhenTheDeploymentHasNoSuchService()
    {
        var controller = WithUser(new DefaultChatController(Mock.Of<IChatService>()));

        (await controller.RewindThread(Guid.NewGuid(), new RewindThreadRequestDto { MessageId = Guid.NewGuid() })).Code.ShouldBe(501);
        (await controller.ForkThread(Guid.NewGuid(), new ForkThreadRequestDto { ThroughMessageId = Guid.NewGuid() })).Code.ShouldBe(501);
    }

    [Fact]
    public async Task ContinueRun_IsAskedForAsTheSignedInUser_WithTheChosenModel()
    {
        var chat = new Mock<IChatService>();
        var runId = Guid.NewGuid();
        var continued = new ContinuedRunDto { RunId = Guid.NewGuid(), ThreadId = Guid.NewGuid() };
        chat.Setup(s => s.ContinueRunAsync(runId, _userId, It.Is<ContinueRunRequestDto?>(r => r!.Model == "m-1"), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<ContinuedRunDto>.Success(continued));
        var controller = WithUser(new DefaultChatController(chat.Object));

        var result = await controller.ContinueRun(runId, new ContinueRunRequestDto { Model = "m-1" });

        result.Succeeded.ShouldBeTrue();
        result.Data!.RunId.ShouldBe(continued.RunId);
    }

    [Fact]
    public async Task ContinueRun_PassesTheRefusalThrough()
    {
        var chat = new Mock<IChatService>();
        var runId = Guid.NewGuid();
        chat.Setup(s => s.ContinueRunAsync(runId, _userId, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<ContinuedRunDto>.Failure("This interrupted turn was already continued.", 409, ErrorCodes.TurnNotContinuable));
        var controller = WithUser(new DefaultChatController(chat.Object));

        var result = await controller.ContinueRun(runId);

        result.Succeeded.ShouldBeFalse();
        result.ErrorCode.ShouldBe(ErrorCodes.TurnNotContinuable);
    }

    [Fact]
    public void ContinueRun_IsAPostOnTheRun_ForSignedInUsers()
    {
        var method = typeof(DefaultChatController).GetMethod(nameof(DefaultChatController.ContinueRun))!;
        method.GetCustomAttributes(typeof(HttpPostAttribute), inherit: true).Cast<HttpPostAttribute>()
            .ShouldHaveSingleItem().Template.ShouldBe("runs/{runId:guid}/continue");
        typeof(DefaultChatController).GetCustomAttributes(typeof(Tnzi.Security.Authorization.ApiAuthorizeAttribute), inherit: true).ShouldNotBeEmpty();
    }

    [Fact]
    public async Task Messages_ArePagedForTheThreadsOwnerOnly()
    {
        var threads = new Mock<IAgentThreadService>();
        var threadId = Guid.NewGuid();
        threads.Setup(t => t.IsOwnerAsync(threadId, _userId)).ReturnsAsync(true);
        threads.Setup(t => t.GetMessagesAsync(threadId, 40, 20))
            .ReturnsAsync(Result<ThreadMessagePageDto>.Success(new ThreadMessagePageDto { HasMore = true }));
        var controller = WithUser(new DefaultThreadController(threads.Object, Mock.Of<IMessageFeedbackService>()));

        var page = await controller.GetMessages(threadId, beforeOrder: 40, limit: 20);

        page.Data!.HasMore.ShouldBeTrue();
        await Should.ThrowAsync<BusinessException>(() => controller.GetMessages(Guid.NewGuid()));
    }

    [Fact]
    public async Task Attachment_IsServedWithItsTypeAndName_AndBrowsersAreToldNotToGuess()
    {
        var threadId = Guid.NewGuid();
        var attachmentId = Guid.NewGuid();
        var attachments = new Mock<IAgentAttachmentService>();
        attachments.Setup(a => a.GetContentAsync(threadId, attachmentId, _userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<AttachmentContentDto>.Success(new AttachmentContentDto { MediaType = "image/png", FileName = "a.png", Content = [1, 2] }));
        var controller = WithUser(new DefaultThreadController(Mock.Of<IAgentThreadService>(), Mock.Of<IMessageFeedbackService>(), attachmentService: attachments.Object));

        var result = await controller.GetAttachment(threadId, attachmentId);

        var file = result.ShouldBeOfType<FileContentResult>();
        file.ContentType.ShouldBe("image/png");
        file.FileDownloadName.ShouldBe("a.png");
        file.FileContents.ShouldBe(new byte[] { 1, 2 });
        controller.Response.Headers["X-Content-Type-Options"].ToString().ShouldBe("nosniff");
    }

    [Fact]
    public async Task AFileAttachment_IsServedAsADownload_InASandbox_WhateverTypeTheClientDeclared()
    {
        var threadId = Guid.NewGuid();
        var attachmentId = Guid.NewGuid();
        var attachments = new Mock<IAgentAttachmentService>();
        attachments.Setup(a => a.GetContentAsync(threadId, attachmentId, _userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<AttachmentContentDto>.Success(new AttachmentContentDto { MediaType = "text/html", FileName = null, Content = [1] }));
        var controller = WithUser(new DefaultThreadController(Mock.Of<IAgentThreadService>(), Mock.Of<IMessageFeedbackService>(), attachmentService: attachments.Object));

        var file = (await controller.GetAttachment(threadId, attachmentId)).ShouldBeOfType<FileContentResult>();

        file.FileDownloadName.ShouldBe("attachment", "a download name makes it Content-Disposition: attachment, never rendered inline");
        controller.Response.Headers["Content-Security-Policy"].ToString().ShouldBe("sandbox");
        controller.Response.Headers["X-Content-Type-Options"].ToString().ShouldBe("nosniff");
    }

    [Fact]
    public async Task Attachment_ThatIsNotTheCallers_IsNotFound()
    {
        var attachments = new Mock<IAgentAttachmentService>();
        attachments.Setup(a => a.GetContentAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), _userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<AttachmentContentDto>.Failure("Attachment not found.", 404, ErrorCodes.AttachmentNotFound));
        var controller = WithUser(new DefaultThreadController(Mock.Of<IAgentThreadService>(), Mock.Of<IMessageFeedbackService>(), attachmentService: attachments.Object));

        (await controller.GetAttachment(Guid.NewGuid(), Guid.NewGuid())).ShouldBeOfType<NotFoundObjectResult>();
    }

    private T WithUser<T>(T controller) where T : ControllerBase
    {
        var user = new Mock<ICurrentUser>();
        user.Setup(u => u.Id).Returns(_userId);
        user.Setup(u => u.IsAuthenticated).Returns(true);

        var services = new Mock<IServiceProvider>();
        var loggers = new Mock<ILoggerFactory>();
        loggers.Setup(f => f.CreateLogger(It.IsAny<string>())).Returns(new Mock<ILogger>().Object);
        services.Setup(sp => sp.GetService(typeof(ILoggerFactory))).Returns(loggers.Object);
        services.Setup(sp => sp.GetService(typeof(ICurrentUser))).Returns(user.Object);

        controller.ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { RequestServices = services.Object } };
        return controller;
    }
}
