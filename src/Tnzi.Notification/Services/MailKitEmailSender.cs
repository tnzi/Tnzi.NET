using MailKit.Security;
using MimeKit;
using ContentType = MimeKit.ContentType;
using MailTransport = MailKit.IMailTransportExtensions;

namespace Tnzi.Notification.Services;

/// <summary>
/// 基于 MailKit 的邮件发送服务
/// </summary>
public class MailKitEmailSender : IEmailSender
{
    private readonly MailSenderOptions _options;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<MailKitEmailSender> _logger;
    private readonly AttachmentOptions _attachments;

    /// <summary>
    /// 初始化一个 <see cref="MailKitEmailSender"/>。
    /// </summary>
    /// <param name="options">
    /// 这一个发送器的 SMTP 配置：默认发送器是 <c>Notification:MailSender</c> 那一节，
    /// 具名发送器是 <c>Notification:MailSenders:{key}</c> 里的一节。同一个类按不同的一节各出一个实例。
    /// </param>
    /// <param name="httpClientFactory">取远程附件用。</param>
    /// <param name="logger">日志。</param>
    /// <param name="attachments">
    /// 附件来源纪律（<c>Notification:Attachments</c>）。不传 = 缺省值：<b>一个本地根目录都不允许</b>，
    /// 远程 URL 只放行过 <c>EgressGuard</c> 的 http/https。缺省方向是关的，所以漏传只会多拒绝、不会放开。
    /// </param>
    public MailKitEmailSender(
        MailSenderOptions options,
        IHttpClientFactory httpClientFactory,
        ILogger<MailKitEmailSender> logger,
        AttachmentOptions? attachments = null)
    {
        _options = Check.NotNull(options);
        _httpClientFactory = Check.NotNull(httpClientFactory);
        _logger = Check.NotNull(logger);
        _attachments = attachments ?? new AttachmentOptions();
    }

    public Task<SendResult> SendToAsync(string to, string? name, string subject, string body, bool isHtml = true, List<EmailAttachment>? attachments = null, CancellationToken cancellationToken = default)
    {
        // 单收件人只是多收件人的一个特例，走同一条发送路径，避免两条路径在开发重定向/附件处理上各自漂移
        return SendAsync(EmailMessage.Create(to, name, subject, body, isHtml, attachments), cancellationToken);
    }

    /// <inheritdoc />
    public Task<SendResult> SendToWithHeadersAsync(
        string to, string? name, string subject, string body, bool isHtml,
        List<EmailAttachment>? attachments,
        IReadOnlyDictionary<string, string>? headers,
        CancellationToken cancellationToken = default)
    {
        var message = EmailMessage.Create(to, name, subject, body, isHtml, attachments);
        if (headers is { Count: > 0 })
            message.Headers = new Dictionary<string, string>(headers, StringComparer.OrdinalIgnoreCase);

        return SendAsync(message, cancellationToken);
    }

    public async Task<SendResult> SendAsync(EmailMessage message, CancellationToken cancellationToken = default)
    {
        Check.NotNull(message);

        var envelope = EmailEnvelope.Normalize(message);
        if (EmailEnvelope.HasNoRecipient(envelope))
        {
            _logger.LogWarning("Email has no recipient. Subject={Subject}", envelope.Subject);
            return SendResult.CreateFailure("Email has no recipient: To, Cc and Bcc are all empty");
        }

        // In development, redirect all outbound email to the configured override address
        var devOverride = _options.DevOverrideEmail;
        if (!string.IsNullOrWhiteSpace(devOverride))
        {
            _logger.LogWarning("[DEV] Email redirected. OriginalRecipients={OriginalRecipients}, Override={Override}, Subject={Subject}", EmailEnvelope.Describe(envelope), devOverride, envelope.Subject);
            envelope = EmailEnvelope.RedirectTo(envelope, devOverride);
        }

        var recipients = EmailEnvelope.Describe(envelope);

        try
        {
            var mimeMessage = new MimeMessage();
            mimeMessage.From.Add(new MailboxAddress(_options.FromName, _options.FromEmail));
            AddAddresses(mimeMessage.To, envelope.To);
            AddAddresses(mimeMessage.Cc, envelope.Cc);
            AddAddresses(mimeMessage.Bcc, envelope.Bcc);
            mimeMessage.Subject = envelope.Subject;
            AddHeaders(mimeMessage, envelope.Headers);

            var bodyBuilder = new BodyBuilder();
            if (envelope.IsHtml)
            {
                bodyBuilder.HtmlBody = envelope.Body;
            }
            else
            {
                bodyBuilder.TextBody = envelope.Body;
            }

            // ★ 附件没能全部装上就不发。见 AddAttachmentsAsync 的说明：
            // 判定必须发生在连 SMTP **之前**，否则就是「发出一封残缺的信，然后报失败」——
            // 而失败会被续发路径捞回来重发，收件人于是收到两封都不对的信。
            var attachmentFailure = await AddAttachmentsAsync(bodyBuilder, envelope.Attachments, cancellationToken);
            if (attachmentFailure != null)
            {
                _logger.LogError("Not sending to {To}: {Reason}", recipients, attachmentFailure);
                return SendResult.CreateFailure(attachmentFailure);
            }

            mimeMessage.Body = bodyBuilder.ToMessageBody();

            using var client = new MailKit.Net.Smtp.SmtpClient();
            var proxy = MailProxySelector.Apply(client, _options.Proxy, _options.UseEnvironmentProxy, _options.SmtpServer, _options.SmtpPort);
            if (proxy != null)
                _logger.LogDebug("Connecting to SMTP {Host}:{Port} through proxy {Proxy}", _options.SmtpServer, _options.SmtpPort, proxy);

            await client.ConnectAsync(_options.SmtpServer, _options.SmtpPort, SocketOptionsFor(_options), cancellationToken);
            if (ShouldAuthenticate(_options))
                await client.AuthenticateAsync(_options.Username, _options.Password, cancellationToken);

            // MailKit 5 把 SendAsync(message) 挪成了 IMailTransportExtensions 上的扩展方法；整个 MailKit 命名空间
            // 引进来会让 MailKit.SendResult 与本模块的 SendResult 撞名，所以按类型调用
            await MailTransport.SendAsync(client, mimeMessage, cancellationToken);
            await client.DisconnectAsync(true, cancellationToken);

            // ★ 返回这封信**真正的** Message-ID（信头里的那一个），不是另造一个追踪号。
            // MimeKit 在构造 MimeMessage 时就生成了它，随信发出去，于是它是唯一一个能把
            // 外部世界的后续消息对回这封信的东西：退信、邮件服务商日志、
            // 以及 email-to-fax 网关几分钟后回的那封确认邮件（它的 In-Reply-To / References
            // 指向的正是这个值）。自造的 `email-{时间戳}-{guid}` 从未出现在那封信里，
            // 拿它去对号永远对不上 —— 看着像个追踪 ID，实际什么也追踪不到。
            var messageId = mimeMessage.MessageId;

            _logger.LogInformation("Email sent successfully to {To}, MessageId: {MessageId}", recipients, messageId);
            return SendResult.CreateSuccess(messageId);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to send email to {To}", recipients);
            return SendResult.CreateFailure(ex.Message);
        }
    }

    /// <summary>
    /// 写入调用方给的额外信头（<c>List-Unsubscribe</c> 这类）。
    /// </summary>
    /// <remarks>
    /// ★ 空名字与含冒号或换行的名字一律跳过：MimeKit 会为它们抛异常，而**一个信头写不进去不该
    /// 让整封信发不出去**。信头是附加信息，正文才是这封信本身。
    /// </remarks>
    /// <remarks><c>internal</c> 是为了让测试直接检查写出来的信头 —— 经 mock 的
    /// <see cref="IEmailSender"/> 是看不见这一步的，而看不见就等于没有覆盖。</remarks>
    internal void AddHeaders(MimeMessage message, IReadOnlyDictionary<string, string>? headers)
    {
        if (headers is not { Count: > 0 })
            return;

        foreach (var (name, value) in headers)
        {
            if (string.IsNullOrWhiteSpace(name) || name.AsSpan().IndexOfAny(':', '\r', '\n') >= 0)
            {
                _logger.LogWarning("Skipping malformed email header name {HeaderName}", name);
                continue;
            }

            try
            {
                message.Headers.Add(name, value ?? string.Empty);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Email header {HeaderName} could not be written; sending without it", name);
            }
        }
    }

    /// <summary>
    /// 这一节配置怎么连 SMTP：不启用 SSL = 明文；启用且端口是 465 = 连上就握 TLS；启用的其余端口 = <b>必须</b> STARTTLS。
    /// </summary>
    /// <remarks>
    /// <para>
    /// ★ 465 是隐式 TLS 的提交端口（RFC 8314）：服务器一连上就等 TLS 握手，而 STARTTLS 等的是服务器先说话：
    /// 只会 STARTTLS 时两边互等到超时，每一封信都记成失败。
    /// </para>
    /// <para>
    /// ★★ <b>刻意不用</b> <see cref="SecureSocketOptions.Auto"/> / <see cref="SecureSocketOptions.StartTlsWhenAvailable"/>：
    /// 服务器不宣告 STARTTLS 时它们悄悄退回明文，而 <c>EnableSsl = true</c> 的部署接下来会把凭据明文发出去。
    /// 配了 SSL 就必须是 SSL，握不上就失败。
    /// </para>
    /// </remarks>
    internal static SecureSocketOptions SocketOptionsFor(MailSenderOptions options)
    {
        if (!options.EnableSsl)
            return SecureSocketOptions.None;

        return options.SmtpPort == ImplicitTlsPort ? SecureSocketOptions.SslOnConnect : SecureSocketOptions.StartTls;
    }

    /// <summary>
    /// 要不要做 SMTP 认证：用户名为空就不做。
    /// </summary>
    /// <remarks>
    /// ★★ 配置校验只在 <c>EnableSsl = true</c> 时要求用户名密码，所以「不带认证的内网中继」（端口 25、不启用 SSL、无凭据）
    /// 是一份合法配置。此前这里无条件 <c>AUTH</c>：服务器不宣告认证时 MailKit 当场抛异常，每一封信都记成失败，
    /// 包括密码重置。
    /// </remarks>
    internal static bool ShouldAuthenticate(MailSenderOptions options) => !string.IsNullOrWhiteSpace(options.Username);

    /// <summary>隐式 TLS 的 SMTP 提交端口（RFC 8314）。</summary>
    private const int ImplicitTlsPort = 465;

    private static void AddAddresses(InternetAddressList target, List<EmailAddress> addresses)
    {
        foreach (var address in addresses)
        {
            target.Add(new MailboxAddress(address.Name ?? address.Address, address.Address));
        }
    }

    /// <summary>
    /// 把附件装进信体。返回 <see langword="null"/> 表示全部装上了，否则是这次投递的失败原因。
    /// </summary>
    /// <remarks>
    /// <para>
    /// ★★ <b>取不到的附件是投递失败，不是可以记一条 warning 就往下走的降级。</b>
    /// 这里曾经三条失败分支都只写日志然后继续，于是信照发、<c>SendResult</c> 照样是成功、
    /// 收件人被记成 <c>Sent</c> —— 而实际到手的是一封没有发票的通知。
    /// </para>
    /// <para>
    /// ★ <b>传真上这件事是彻底的</b>：<c>FaxEnvelope</c> 按网关要求把正文置空，
    /// 一份传真的全部内容就是那个 PDF。附件丢了就是<b>发出一份什么都没有的传真并记为已投递</b>。
    /// 模块自己的注释早写着这条原则（「承载渠道发不出去，就别装作发得出去」），
    /// 只是那两道守卫都建在配置层面，覆盖不到发信那一刻的取件失败。
    /// </para>
    /// <para>
    /// ★ <b>为什么收集原因而不是抛异常</b>：调用方要在<b>连 SMTP 之前</b>就掉头。抛出去会被
    /// 外层 catch 记成 "Failed to send email"，读日志的人会以为是 SMTP 出了问题。
    /// </para>
    /// <para>
    /// ★★ <b>取件前先过来源纪律</b>（<see cref="AttachmentSourcePolicy"/>，与创建入口同一条规则）：
    /// 实体里的 <c>FilePath</c> 曾经原样来自请求体，而这个发送器按它读任意本地文件 / 取任意 URL。
    /// 入口那道门挡住新请求；这一道挡住落库后 DNS 已变的 URL、旧行、以及消费方绕过服务层直接调
    /// <c>IEmailSender</c> 的路径。再加一道大小上限 —— 一个指向几 GB 的 URL 能把进程内存打满。
    /// </para>
    /// </remarks>
    private async Task<string?> AddAttachmentsAsync(BodyBuilder bodyBuilder, List<EmailAttachment>? attachments, CancellationToken cancellationToken)
    {
        if (attachments is not { Count: > 0 })
        {
            return null;
        }

        foreach (var attachment in attachments)
        {
            var contentType = ContentType.Parse(attachment.ContentType);

            // 优先使用内存数据
            if (attachment.Content != null)
            {
                bodyBuilder.Attachments.Add(attachment.FileName, attachment.Content, contentType);
            }
            else if (!string.IsNullOrEmpty(attachment.FilePath))
            {
                var violation = await AttachmentSourcePolicy.DescribeViolationAsync(attachment.FilePath, _attachments, cancellationToken);
                if (violation != null)
                {
                    _logger.LogWarning("Attachment source rejected: {FileName}: {Reason}", attachment.FileName, violation);
                    return $"Attachment '{attachment.FileName}' has a disallowed source: {violation}";
                }

                // 先判断 URL，再判断本地文件
                if (AttachmentSourcePolicy.IsRemoteUrl(attachment.FilePath, out var uri))
                {
                    var failure = await DownloadAttachmentAsync(bodyBuilder, attachment, uri, contentType, cancellationToken);
                    if (failure != null)
                        return failure;
                }
                else if (File.Exists(attachment.FilePath))
                {
                    var length = new FileInfo(attachment.FilePath).Length;
                    if (length > _attachments.MaxAttachmentBytes)
                    {
                        _logger.LogWarning("Attachment file exceeds the size limit: {FileName} ({Length} bytes > {Limit})", attachment.FileName, length, _attachments.MaxAttachmentBytes);
                        return $"Attachment '{attachment.FileName}' is {length} bytes, above Notification:Attachments:MaxAttachmentBytes ({_attachments.MaxAttachmentBytes}).";
                    }

                    // ★ 带上已解析的 ContentType：不给的话 MimeKit 按扩展名嗅探，
                    // 而 FaxEnvelope 特意把 MIME 归一成 application/pdf 正是因为网关只认它。
                    await bodyBuilder.Attachments.AddAsync(attachment.FilePath, contentType, cancellationToken);
                }
                else
                {
                    _logger.LogWarning("Attachment file not found: {FileName}, FilePath: {FilePath}", attachment.FileName, attachment.FilePath);
                    return $"Attachment '{attachment.FileName}' was not found at the recorded path.";
                }
            }
            else
            {
                _logger.LogWarning("Attachment has no content and no file path: {FileName}", attachment.FileName);
                return $"Attachment '{attachment.FileName}' carries neither content nor a file path.";
            }
        }

        return null;
    }

    /// <summary>
    /// 按 URL 取远程附件，读到 <see cref="AttachmentOptions.MaxAttachmentBytes"/> 就停。
    /// 成功返回 <see langword="null"/>，否则返回失败原因。
    /// </summary>
    /// <remarks>
    /// <para>
    /// ★ 上限必须在<b>读流的过程中</b>生效：只看 <c>Content-Length</c> 挡不住不报长度的响应（分块传输），
    /// 而先整个读进来再量长度，内存早已被占掉了。
    /// </para>
    /// <para>
    /// ★★ <b>重定向不跟。</b><see cref="AttachmentSourcePolicy"/> 里的 <c>EgressGuard</c> 只审原始 URL；
    /// 一个公网地址回 <c>302</c> 指向云元数据 / 内网，自动跟随的客户端会把第二跳直接发出去，回应装进信里寄走，
    /// 而检查全过。所以这里用的是 <see cref="NotificationHttpClientNames.Attachments"/> 那个禁自动重定向的
    /// 具名客户端，并且任何 3xx 都当取件失败 —— 消费方把重定向开回来也绕不过这一句。
    /// </para>
    /// </remarks>
    private async Task<string?> DownloadAttachmentAsync(
        BodyBuilder bodyBuilder, EmailAttachment attachment, Uri uri, ContentType contentType, CancellationToken cancellationToken)
    {
        var limit = _attachments.MaxAttachmentBytes;
        using var httpClient = _httpClientFactory.CreateClient(NotificationHttpClientNames.Attachments);
        try
        {
            using var response = await httpClient.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            if ((int)response.StatusCode is >= 300 and < 400)
            {
                _logger.LogWarning("Remote attachment answered a redirect, which is not followed: {FilePath} -> {Location} ({StatusCode})",
                    attachment.FilePath, response.Headers.Location, (int)response.StatusCode);
                return $"Attachment '{attachment.FileName}' could not be downloaded: the server answered a redirect ({(int)response.StatusCode}), and redirects are not followed.";
            }

            response.EnsureSuccessStatusCode();

            if (response.Content.Headers.ContentLength is { } declared && declared > limit)
            {
                _logger.LogWarning("Remote attachment exceeds the size limit: {FileName} ({Length} bytes > {Limit})", attachment.FileName, declared, limit);
                return $"Attachment '{attachment.FileName}' is {declared} bytes, above Notification:Attachments:MaxAttachmentBytes ({limit}).";
            }

            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            var buffer = new MemoryStream();
            var chunk = new byte[81920];
            int read;
            while ((read = await stream.ReadAsync(chunk, cancellationToken)) > 0)
            {
                if (buffer.Length + read > limit)
                {
                    _logger.LogWarning("Remote attachment exceeds the size limit while downloading: {FileName} (> {Limit} bytes)", attachment.FileName, limit);
                    return $"Attachment '{attachment.FileName}' exceeds Notification:Attachments:MaxAttachmentBytes ({limit}).";
                }

                buffer.Write(chunk, 0, read);
            }

            bodyBuilder.Attachments.Add(attachment.FileName, buffer.ToArray(), contentType);
            return null;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Failed to download attachment from URL: {FilePath}", attachment.FilePath);
            return $"Attachment '{attachment.FileName}' could not be downloaded: {ex.Message}";
        }
    }

}

