namespace Tnzi.Chat.Services;

public class ConversationService : ApplicationService, IConversationService
{
    private readonly IRepository<Conversation, Guid> _conversationRepository;
    private readonly IRepository<ConversationMember, Guid> _memberRepository;
    private readonly IRepository<ChatMessage, Guid> _messageRepository;
    private readonly IRepository<MessageBlock, Guid> _messageBlockRepository;
    private readonly IChatContactService _contactService;
    private readonly IPresenceService _presence;
    private readonly IOptionsSnapshot<ChatOptions> _options;
    private readonly IChatAccessService _access;

    /// <summary>
    /// 「这个人本来就读得到这份文件吗」。可空：契约在 <c>Tnzi</c> 核心，实现随
    /// <c>Tnzi.Storage</c> 注册，没加载存储模块的应用解析不到它 —— 那时带文件的消息
    /// <b>被拒绝</b>（501）而不是跳过校验。
    /// </summary>
    private readonly IFileReadAccessProbe? _fileAccess;

    /// <summary>单聊对象的租户边界（<c>User</c> 不是 <c>IMultiTenant</c>，见 <see cref="GetOrCreateDirectAsync"/>）。</summary>
    private readonly IUserTenantScopeProvider _userScope;

    /// <summary>新建单聊前确认对象账号存在（租户边界不裁剪时不查库，答不了这一问）。</summary>
    private readonly IRepository<User, Guid> _userRepository;

    /// <summary>
    /// 超管名单（可选：只有加载了 Authorization 才有超管概念）。单聊对象与群成员一样不能是超管，
    /// 见 <see cref="IsDirectChatTargetAsync"/>。
    /// </summary>
    private readonly IFunctionAuthorizationService? _functionAuthorization;

    /// <summary>界面上显示的角色名（可选：未注册时成员与单聊对象不带角色）。</summary>
    private readonly ChatRoleLabelResolver? _roleLabels;

    public ConversationService(
        IServiceProvider serviceProvider,
        IRepository<Conversation, Guid> conversationRepository,
        IRepository<ConversationMember, Guid> memberRepository,
        IRepository<ChatMessage, Guid> messageRepository,
        IRepository<MessageBlock, Guid> messageBlockRepository,
        IChatContactService contactService,
        IPresenceService presence,
        IOptionsSnapshot<ChatOptions> options,
        IChatAccessService access,
        IUserTenantScopeProvider userScope,
        IRepository<User, Guid> userRepository,
        IFileReadAccessProbe? fileAccess = null,
        IFunctionAuthorizationService? functionAuthorization = null,
        ChatRoleLabelResolver? roleLabels = null) : base(serviceProvider)
    {
        _conversationRepository = Check.NotNull(conversationRepository);
        _memberRepository = Check.NotNull(memberRepository);
        _messageRepository = Check.NotNull(messageRepository);
        _messageBlockRepository = Check.NotNull(messageBlockRepository);
        _contactService = Check.NotNull(contactService);
        _presence = Check.NotNull(presence);
        _options = Check.NotNull(options);
        _access = Check.NotNull(access);
        _userScope = Check.NotNull(userScope);
        _userRepository = Check.NotNull(userRepository);
        _fileAccess = fileAccess;
        _functionAuthorization = functionAuthorization;
        _roleLabels = roleLabels;
    }

    /// <summary>每个用户要显示的角色名；关闭或未注册时为空字典（不查库）。</summary>
    private async Task<IReadOnlyDictionary<Guid, IReadOnlyList<string>>> ResolveRoleLabelsAsync(IEnumerable<Guid> userIds)
    {
        if (_roleLabels is null || !_roleLabels.Enabled)
            return new Dictionary<Guid, IReadOnlyList<string>>();
        return await _roleLabels.ResolveAsync(userIds);
    }

    internal static string DirectKeyFor(Guid a, Guid b) =>
        a.CompareTo(b) <= 0 ? $"{a:N}:{b:N}" : $"{b:N}:{a:N}";

    /// <summary>
    /// 调用者在这个会话里的在册成员行；会话已被解散 / 删除时为 <c>null</c>。
    /// </summary>
    /// <remarks>
    /// ★ 解散与管理端删除只软删会话行，成员行不实现软删、<c>RemovedAt</c> 仍为空。只问成员行的话，
    /// 管理员因违规删掉的会话，成员凭原会话 id 照样读得到全部历史与搜索结果。会话存在性与成员关系在同一条查询里判。
    /// </remarks>
    private async Task<ConversationMember?> GetActiveMemberAsync(Guid conversationId, Guid userId)
    {
        var liveConversations = _conversationRepository.AsQueryable();
        return await _memberRepository.AsQueryable()
            .Where(m => m.ConversationId == conversationId && m.UserId == userId && m.RemovedAt == null
                        && liveConversations.Any(c => c.Id == m.ConversationId))
            .FirstOrDefaultAsync();
    }

    /// <summary>
    /// 能不能与这个账号新建单聊：账号存在，且不是超管。
    /// </summary>
    /// <remarks>
    /// 对象 id 是调用方直接给的。群成员写入早就静默剔除超管，单聊却只拒绝空 id 与自己：业务用户直接给一个超管 id
    /// 就能与运维账号建立单聊（超管持全部权限码，投递照常放行），给一个随机 GUID 则建出一个对方成员不存在的会话。
    /// 两种情形答同一个 404，不泄露这个 id 是不是超管。
    /// </remarks>
    private async Task<bool> IsDirectChatTargetAsync(Guid userId)
    {
        if (!await _userRepository.ExistsAsync(userId))
            return false;

        if (_functionAuthorization == null)
            return true;

        var superAdmins = await _functionAuthorization.GetSuperAdminUserIdsAsync();
        return !superAdmins.Contains(userId);
    }

    /// <summary>
    /// 保存跟踪着的成员行上改过的列。
    /// </summary>
    /// <remarks>
    /// ★ 不用仓储的 <c>UpdateAsync</c>：它把实体整个标成 Modified，生成一条写全部列的 UPDATE，
    /// 于是读出这一行之后别的请求提交的改动（最要紧的是群主移出成员写下的 <c>RemovedAt</c>）被这份快照写回去：
    /// 被移出的人点一下「已读」就回到了群里。跟踪着的实体经 SaveChanges 只写真正改过的列。
    /// </remarks>
    private Task SaveMemberChangesAsync(CancellationToken cancellationToken = default)
        => _memberRepository.SaveChangesAsync(cancellationToken);

    public async Task<Result<ConversationDto>> GetOrCreateDirectAsync(Guid otherUserId)
    {
        var me = GetRequiredCurrentUser().Id!.Value;
        if (otherUserId == Guid.Empty || otherUserId == me)
            return Fail<ConversationDto>("Invalid target user.", 400);

        // 别家租户的账号与不存在的账号答同一个 404。不拦的话，会话行建在本租户里、对方永远看不见，
        // 而本租户这一侧照样拿得到对方的资料（名字、头像）：借一次单聊把目录的租户边界绕过去。
        if (!await _userScope.ContainsAsync(otherUserId))
            return Fail<ConversationDto>("User not found.", 404);

        var key = DirectKeyFor(me, otherUserId);

        var existing = await _conversationRepository.FirstOrDefaultAsync(c => c.DirectKey == key);
        if (existing != null)
        {
            // Re-initiating a chat re-surfaces a conversation I previously hid/deleted
            // (my list entry only; the ClearedAt watermark still hides old history).
            var mine = await _memberRepository.AsQueryable(withTracking: true)
                .FirstOrDefaultAsync(m => m.ConversationId == existing.Id && m.UserId == me && m.RemovedAt == null && m.IsHidden);
            if (mine != null)
            {
                mine.IsHidden = false;
                // 跟踪着的实体：SaveChanges 只写改过的列（见 SaveMemberChangesAsync）。
                await SaveMemberChangesAsync();
            }
            return Ok(await MapConversationAsync(existing));
        }

        // 只在新建时判：既有会话（例如超管主动发起的那一个）照常能被对方重新打开。
        if (!await IsDirectChatTargetAsync(otherUserId))
            return Fail<ConversationDto>("User not found.", 404);

        try
        {
            var conv = await ExecuteInUnitOfWorkAsync(async ct =>
            {
                var c = new Conversation
                {
                    Type = ConversationType.Direct,
                    DirectKey = key,
                    MemberCount = 2
                };
                await _conversationRepository.InsertAsync(c, ct);
                await _memberRepository.InsertManyAsync(new[]
                {
                    new ConversationMember { ConversationId = c.Id, UserId = me, Role = MemberRole.Member },
                    new ConversationMember { ConversationId = c.Id, UserId = otherUserId, Role = MemberRole.Member }
                }, ct);
                return c;
            });
            return Ok(await MapConversationAsync(conv));
        }
        catch (DbUpdateException)
        {
            var raced = await _conversationRepository.FirstOrDefaultAsync(c => c.DirectKey == key);
            if (raced != null) return Ok(await MapConversationAsync(raced));
            throw;
        }
    }

    public async Task<Result<ChatMessageDto>> SendMessageAsync(Guid conversationId, SendMessageDto input)
    {
        Check.NotNull(input);
        var me = GetRequiredCurrentUser().Id!.Value;

        var member = await GetActiveMemberAsync(conversationId, me);
        if (member == null)
            return Fail<ChatMessageDto>("You are not a member of this conversation.", 403);

        // ★★ 白名单，不是 `!= System`：System 是框架的带外通道，唯一合法产生者是
        // GroupService.SystemMessageAsync 与 BroadcastService.DeliverAsync（一律 SenderId = null）。
        // 此前这里只按「是不是媒体」分支，于是群里任意成员发一条 contentType=System 的消息，
        // 前端就按框架系统提示渲染 —— 居中、无发件人、与 `[Group created]` 逐字不可区分，
        // 拿来伪造「本群已迁移，请到 https://… 继续」或掩盖成员变更记录都行。
        // 入参兼容数字，未定义的整数一并拒绝（预览与前端分支对它的行为未定义）。
        var carriesFile = input.ContentType is MessageContentType.Image or MessageContentType.File;
        if (input.ContentType != MessageContentType.Text && !carriesFile)
            return Fail<ChatMessageDto>("Unsupported message content type.", 400);

        if (!carriesFile && string.IsNullOrWhiteSpace(input.Content))
            return Fail<ChatMessageDto>("Message content is required.", 400);

        // ★ 越界的正文在 SQL Server / PostgreSQL 上是一次 DbUpdateException（给用户一个 500），
        // 正确的答复是 400。同文件里 UpdateMemberSettingsAsync 早就为备注与别名做了这件事。
        // 夹具跑的 SQLite 不强制列宽，所以这条缺失在测试里完全看不出来。
        var tooLong = ChatFieldLimits.Exceeded(input.Content, ChatFieldLimits.MessageContent, "Message content");
        if (tooLong != null)
            return Fail<ChatMessageDto>(tooLong, 400);

        if (carriesFile)
        {
            // Deployment-level feature gate; the frontend hides the attachment entry
            // when disabled, but the write path must be enforced here regardless.
            if (!_options.Value.EnableFileMessages)
                return Fail<ChatMessageDto>("File and image messages are disabled.", 403);
            if (string.IsNullOrWhiteSpace(input.FileId))
                return Fail<ChatMessageDto>("File reference is required for media messages.", 400);

            // 文件名是调用方原样给的、与正文同一条写入路径，同样按列宽挡在这里（越界 = 生产 500，
            // 消息不落库而 Storage 里已上传的文件成了孤儿）。FileId 经下面的 Guid 解析天然有界。
            var fileNameTooLong = ChatFieldLimits.Exceeded(input.FileName, ChatFieldLimits.FileName, "File name");
            if (fileNameTooLong != null)
                return Fail<ChatMessageDto>(fileNameTooLong, 400);

            // ★★★ 引用一个文件 id = 把那份文件**发布**给这个会话的全部成员：一条
            // FileReference 落库之后，ChatFileReferenceAccessResolver 只要看到「你是在册成员」
            // 就放行。不问一句归属的话，攻击者与任意用户建一个直聊、发一条 FileId 指向对方
            // 私密文件的消息，然后就能下载它 —— 被移出群的人也能在另一个会话里重新引用回来。
            // EnableFileMessages 关掉也挡不住：那道开关只看内容类型，而 FileId 是无条件复制的。
            var denial = await RejectFileReferenceAsync(input.FileId!);
            if (denial != null)
                return denial;
        }
        else if (!string.IsNullOrWhiteSpace(input.FileId))
        {
            // ★ 文本/系统消息不接受文件引用。它们绕过上面整段校验却照样把 FileId 复制进实体，
            // 于是同一条越权引用换个 ContentType 就成立了。
            return Fail<ChatMessageDto>("Only image and file messages may carry a file reference.", 400);
        }

        var conv = await _conversationRepository.AsQueryable()
            .FirstOrDefaultAsync(c => c.Id == conversationId);
        if (conv == null)
            return Fail<ChatMessageDto>("Conversation not found.", 404);

        // Active recipients (excluding me). Only the ids: the rows themselves are never written back (see below).
        var otherIds = await _memberRepository.AsQueryable()
            .Where(m => m.ConversationId == conversationId && m.UserId != me && m.RemovedAt == null)
            .Select(m => m.UserId)
            .ToListAsync();

        // Recipients who currently can't use chat (no chat.use) - isolated from this message.
        var disabled = await _access.FilterDisabledAsync(otherIds);

        // Direct chat whose sole recipient is disabled: intercept. Persist nothing and
        // surface a message so the sender's UI can explain the delivery failure. Because
        // the message never lands, the recipient can never see it - even after re-enable.
        if (conv.Type == ConversationType.Direct && otherIds.Count > 0 && otherIds.All(disabled.Contains))
            return Fail<ChatMessageDto>("This user is currently unavailable and can't receive messages.", 403);

        var now = DateTime.UtcNow;
        var preview = ChatPreview.Build(input.ContentType, input.Content);
        // Only deliverable (non-disabled) recipients get unread bumps + realtime pushes.
        var deliveredIds = otherIds.Where(id => !disabled.Contains(id)).ToList();

        var message = await ExecuteInUnitOfWorkAsync(async ct =>
        {
            // ★★ 会话与成员行一律在数据库端只改这几列（ExecuteUpdate），不把上面读到的快照整行写回去。
            // 快照读在这次提交之前好几个往返（权限库查询、插消息），窗口里别的请求可能已经提交了：
            // 群主把 B 移出群（RemovedAt）、B 删除了聊天或静音、另一条消息给 C 的未读 +1、群被改名或解散。
            // 整行写回会把这些全部静默撤销：被移出的人回到群里、重新读得到消息与文件，两条并发消息只记一条未读。
            // 裸 SQL 默认不进工作单元的事务，先把事务开起来，回滚才撤得掉它们。
            await _memberRepository.EnsureTransactionStartedAsync(ct);

            var msg = new ChatMessage
            {
                ConversationId = conversationId,
                SenderId = me,
                SentAt = now,
                ContentType = input.ContentType,
                Content = input.Content ?? string.Empty,
                FileId = input.FileId,
                FileName = input.FileName,
                FileSize = input.FileSize
            };
            await _messageRepository.InsertAsync(msg, ct);

            await _conversationRepository.AsQueryable()
                .Where(c => c.Id == conversationId)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(c => c.LastMessageAt, now)
                    .SetProperty(c => c.LastMessagePreview, preview)
                    .SetProperty(c => c.LastModificationTime, now)
                    .SetProperty(c => c.LastModifierId, me), ct);

            // Deliver to able recipients: bump unread + re-surface a hidden conversation.
            // Unread is incremented in the database, and RemovedAt is re-checked there: a member removed
            // while this message was being sent is neither touched nor counted.
            if (deliveredIds.Count > 0)
            {
                await _memberRepository.AsQueryable()
                    .Where(m => m.ConversationId == conversationId && m.RemovedAt == null && deliveredIds.Contains(m.UserId))
                    .ExecuteUpdateAsync(s => s
                        .SetProperty(m => m.UnreadCount, m => m.UnreadCount + 1)
                        .SetProperty(m => m.IsHidden, false), ct);
            }

            // Isolation rows for disabled recipients: they will never see this message,
            // even after re-enable. FK filled from the nav property on SaveChanges (the
            // message Id is only generated at commit).
            if (disabled.Count > 0)
            {
                var blocks = otherIds.Where(disabled.Contains)
                    .Select(id => new MessageBlock { Message = msg, UserId = id })
                    .ToList();
                await _messageBlockRepository.InsertManyAsync(blocks, ct);
            }

            // Sending into a conversation I previously hid re-surfaces it for me too.
            if (member.IsHidden)
            {
                await _memberRepository.AsQueryable()
                    .Where(m => m.ConversationId == conversationId && m.UserId == me && m.RemovedAt == null)
                    .ExecuteUpdateAsync(s => s.SetProperty(m => m.IsHidden, false), ct);
            }

            return (ChatMessage?)msg;
        });

        if (message == null)
            return Fail<ChatMessageDto>("Conversation not found.", 404);

        var dto = message.MapTo<ChatMessageDto>();
        var senderProfiles = await _contactService.ResolveProfilesAsync(new[] { me });
        if (senderProfiles.TryGetValue(me, out var senderProfile))
        {
            dto.SenderName = senderProfile.Name;
            dto.SenderAvatarFileId = senderProfile.AvatarFileId;
        }

        if (EventBus != null)
        {
            await EventBus.PublishAsync(new ConversationMessageSentEvent
            {
                ConversationId = conversationId,
                MessageId = message.Id,
                SenderId = me,
                ContentType = message.ContentType,
                Preview = preview,
                RecipientUserIds = deliveredIds,
                Message = dto
            });
        }

        return Ok(dto, "Message sent");
    }

    /// <summary>
    /// 这个文件 id 能不能被当前用户贴进会话。<see langword="null"/> = 可以。
    /// </summary>
    /// <remarks>
    /// <para>
    /// ★ <b>判据是「这个人本来就读得到它吗」</b>，不是「他有没有上传过它」：转发一份别人
    /// 发给我的文件是聊天里正常的动作，而它与「先下载再重新上传」等价。
    /// </para>
    /// <para>
    /// ★★ 探针不认请求级凭据（URL 签名令牌 / 分享链接授予），见 <c>IFileReadAccessProbe</c>：
    /// 一条限次数、会过期的分享链接不该被换成一条永久引用。
    /// </para>
    /// <para>
    /// ★★ <b>存储模块缺席时拒绝，不是跳过。</b>`[FileField]` 的引用登记本来就是存储模块的
    /// 机制，没有它这个字段落库之后没有任何人会去追踪它；而「跳过校验」与「校验通过」
    /// 在接口上完全一致。501 而不是 503：这不是暂时性故障，重试永远不会好。
    /// </para>
    /// </remarks>
    private async Task<Result<ChatMessageDto>?> RejectFileReferenceAsync(string fileId)
    {
        // 不是 Guid 的值在 `[FileField]` 那一侧会被**静默忽略**（不产生引用行），
        // 于是它既不受追踪也不受清理 —— 与其留一个安静的空操作，不如当场说不。
        if (!Guid.TryParse(fileId, out var id) || id == Guid.Empty)
            return Fail<ChatMessageDto>("The file reference is not a valid file id.", 400);

        if (_fileAccess == null)
        {
            return Fail<ChatMessageDto>(
                "File and image messages need the storage module. Load Tnzi.Storage, "
                + "or turn Chat:EnableFileMessages off.", 501);
        }

        if (!await _fileAccess.CanReadAsync(id))
        {
            // 与「文件不存在」回答同一句话：分开回答会让这个端点变成一个
            // 「这个文件 id 存不存在」的探针，而实体 ID 是顺序 GUID，可枚举性本来就高。
            return Fail<ChatMessageDto>("That file cannot be attached to this conversation.", 403);
        }

        return null;
    }

    public async Task<Result<MessageThreadDto>> GetMessagesAsync(Guid conversationId, MessageThreadQueryDto query)
    {
        Check.NotNull(query);
        var me = GetRequiredCurrentUser().Id!.Value;
        var member = await GetActiveMemberAsync(conversationId, me);
        if (member == null)
            return Fail<MessageThreadDto>("You are not a member of this conversation.", 403);

        var limit = query.Limit <= 0 || query.Limit > 100 ? 30 : query.Limit;

        // NOTE: cursor filters strictly on SentAt. Messages sharing the EXACT same SentAt millisecond
        // as the cursor may be skipped across a page boundary - rare at human message rates.
        // A monotonic sequence column would fix this fully; deferred to a later iteration.
        DateTime? beforeAt = null;
        if (query.Before.HasValue)
        {
            var cursor = await _messageRepository.FindAsync(query.Before.Value);
            beforeAt = cursor?.SentAt;
        }

        // Messages isolated from me (received while I couldn't use chat) stay hidden even
        // after I'm re-enabled. Correlated NOT EXISTS (column-to-column) rather than a
        // materialized `Contains`, which mis-translates for Guid collections on SQLite.
        var myBlocks = _messageBlockRepository.AsQueryable().Where(b => b.UserId == me);

        var q = _messageRepository.AsQueryable()
            .Where(m => m.ConversationId == conversationId);
        if (member.ClearedAt.HasValue)
            q = q.Where(m => m.SentAt > member.ClearedAt.Value);
        q = q.Where(m => !myBlocks.Any(b => b.MessageId == m.Id));
        if (beforeAt.HasValue)
            q = q.Where(m => m.SentAt < beforeAt.Value);

        var page = await q.OrderByDescending(m => m.SentAt).ThenByDescending(m => m.Id).Take(limit + 1).ToListAsync();

        var hasMore = page.Count > limit;
        var slice = page.Take(limit).OrderBy(m => m.SentAt).ThenBy(m => m.Id).ToList();

        var senderIds = slice.Where(m => m.SenderId.HasValue).Select(m => m.SenderId!.Value).Distinct().ToList();
        var profiles = await _contactService.ResolveProfilesAsync(senderIds);
        var dtos = slice.Select(m =>
        {
            var dto = m.MapTo<ChatMessageDto>();
            if (m.SenderId.HasValue && profiles.TryGetValue(m.SenderId.Value, out var p))
            {
                dto.SenderName = p.Name;
                dto.SenderAvatarFileId = p.AvatarFileId;
            }
            return dto;
        }).ToList();

        return Ok(new MessageThreadDto { Messages = dtos, HasMore = hasMore });
    }

    /// <summary>成员展示顺序：群主恒第一，其余按入群顺序（CreationTime，再按 Id 定序）。</summary>
    private static List<ConversationMember> OrderMembers(IEnumerable<ConversationMember> members, Guid? ownerId)
        => members
            .OrderByDescending(m => ownerId.HasValue && m.UserId == ownerId.Value)
            .ThenBy(m => m.CreationTime)
            .ThenBy(m => m.Id)
            .ToList();

    internal async Task<ConversationDto> MapConversationAsync(Conversation conv)
    {
        var me = CurrentUser?.Id;
        var members = OrderMembers(
            await _memberRepository.ToListAsync(m => m.ConversationId == conv.Id && m.RemovedAt == null),
            conv.OwnerId);
        var ids = members.Select(m => m.UserId).ToList();
        var profiles = await _contactService.ResolveProfilesAsync(ids);
        var presenceMap = (await _presence.ResolveEffectiveAsync(ids)).ToDictionary(p => p.UserId);
        var roleLabels = await ResolveRoleLabelsAsync(ids);
        var mine = me.HasValue ? members.FirstOrDefault(m => m.UserId == me.Value) : null;

        var dto = new ConversationDto
        {
            Id = conv.Id,
            Type = conv.Type,
            Title = conv.Title ?? string.Empty,
            AvatarFileId = conv.AvatarFileId,
            OwnerId = conv.OwnerId,
            MemberCount = conv.MemberCount,
            LastMessageAt = conv.LastMessageAt,
            Notice = conv.Notice,
            IsSticky = mine?.IsSticky ?? false,
            IsMuted = mine?.IsMuted ?? false,
            MyRemark = mine?.Remark,
            MyAlias = mine?.Alias,
            Members = members.Select(m =>
            {
                profiles.TryGetValue(m.UserId, out var p);
                presenceMap.TryGetValue(m.UserId, out var pr);
                return new ConversationMemberDto
                {
                    UserId = m.UserId,
                    Name = p?.Name ?? string.Empty,
                    AvatarFileId = p?.AvatarFileId,
                    Role = m.Role,
                    Alias = m.Alias,
                    Status = pr?.Status,
                    LastSeenAt = pr?.LastSeenAt,
                    Roles = roleLabels.TryGetValue(m.UserId, out var labels) ? labels.ToList() : null
                };
            }).ToList()
        };
        return dto;
    }

    public async Task<Result<IReadOnlyList<ConversationListItemDto>>> GetMyConversationsAsync()
    {
        var me = GetRequiredCurrentUser().Id!.Value;

        // Hidden conversations are excluded; any incoming message flips IsHidden
        // back to false server-side, so they re-surface automatically.
        var members = await _memberRepository.ToListAsync(m => m.UserId == me && m.RemovedAt == null && !m.IsHidden);
        if (members.Count == 0)
            return Ok<IReadOnlyList<ConversationListItemDto>>(new List<ConversationListItemDto>());

        var convIds = members.Select(m => m.ConversationId).ToHashSet();
        var conversations = await _conversationRepository.ToListAsync(c => convIds.Contains(c.Id));
        var convById = conversations.ToDictionary(c => c.Id);

        // Batch-load every active member of these conversations once, then resolve the
        // Direct other-party in memory. This avoids N+1 member queries on the conversation
        // list - a hot path called whenever a user opens the chat window.
        var allMembers = await _memberRepository.ToListAsync(m => convIds.Contains(m.ConversationId) && m.RemovedAt == null);
        var otherIdsByConv = allMembers
            .Where(m => m.UserId != me)
            .GroupBy(m => m.ConversationId)
            .ToDictionary(g => g.Key, g => g.Select(m => m.UserId).ToList());

        var directOtherById = new Dictionary<Guid, Guid>();
        foreach (var conv in conversations.Where(c => c.Type == ConversationType.Direct))
        {
            if (otherIdsByConv.TryGetValue(conv.Id, out var ids) && ids.Count > 0)
                directOtherById[conv.Id] = ids[0];
        }

        // Group composite avatars: owner always first, then the earliest joined members
        // (join order). Computed from the already-loaded member batch - no extra query.
        var avatarTake = Math.Clamp(_options.Value.GroupAvatarMemberCount, 1, 9);
        var ownerByConv = conversations
            .Where(c => c.Type == ConversationType.Group)
            .ToDictionary(c => c.Id, c => c.OwnerId);
        var groupAvatarIdsByConv = allMembers
            .Where(m => ownerByConv.ContainsKey(m.ConversationId))
            .GroupBy(m => m.ConversationId)
            .ToDictionary(
                g => g.Key,
                g => OrderMembers(g, ownerByConv.GetValueOrDefault(g.Key))
                    .Take(avatarTake).Select(m => m.UserId).ToList());

        var profileIds = directOtherById.Values
            .Concat(groupAvatarIdsByConv.Values.SelectMany(ids => ids))
            .Distinct().ToList();
        var profiles = await _contactService.ResolveProfilesAsync(profileIds);

        var items = new List<ConversationListItemDto>();
        foreach (var member in members)
        {
            if (!convById.TryGetValue(member.ConversationId, out var conv)) continue;

            string title;
            string? avatar = conv.AvatarFileId;
            if (conv.Type == ConversationType.System)
            {
                title = "System Notifications";
            }
            else if (conv.Type == ConversationType.Group)
            {
                title = conv.Title ?? "Group";
            }
            else
            {
                var otherId = directOtherById.TryGetValue(conv.Id, out var oid) ? oid : Guid.Empty;
                title = profiles.TryGetValue(otherId, out var p) ? p.Name : string.Empty;
                avatar = profiles.TryGetValue(otherId, out var p2) ? p2.AvatarFileId : null;
            }

            List<ChatContactDto>? memberAvatars = null;
            if (conv.Type == ConversationType.Group && groupAvatarIdsByConv.TryGetValue(conv.Id, out var avatarIds))
            {
                memberAvatars = avatarIds.Select(uid => profiles.TryGetValue(uid, out var mp)
                    ? mp
                    : new ChatContactDto { UserId = uid }).ToList();
            }

            items.Add(new ConversationListItemDto
            {
                Id = conv.Id,
                Type = conv.Type,
                Title = title,
                AvatarFileId = avatar,
                LastMessagePreview = conv.LastMessagePreview,
                LastMessageAt = conv.LastMessageAt,
                UnreadCount = member.UnreadCount,
                IsMuted = member.IsMuted,
                MemberCount = conv.MemberCount,
                IsSticky = member.IsSticky,
                Remark = member.Remark,
                PeerUserId = conv.Type == ConversationType.Direct && directOtherById.TryGetValue(conv.Id, out var pid) ? pid : null,
                MemberAvatars = memberAvatars,
            });
        }

        // 富化 Direct peer 在线状态 + chat.use 禁用标识
        var peerIds = items.Where(i => i.PeerUserId.HasValue).Select(i => i.PeerUserId!.Value).Distinct().ToList();
        if (peerIds.Count > 0)
        {
            var presenceMap = (await _presence.ResolveEffectiveAsync(peerIds)).ToDictionary(p => p.UserId);
            // A peer who lost chat.use gets a distinct "unavailable" marker in the list
            // (the conversation stays, but they can no longer take part). Empty when the
            // gate is inactive → no one flagged.
            var disabledPeers = await _access.FilterDisabledAsync(peerIds);
            var peerRoles = await ResolveRoleLabelsAsync(peerIds);
            foreach (var i in items.Where(i => i.PeerUserId.HasValue))
            {
                if (presenceMap.TryGetValue(i.PeerUserId!.Value, out var pr)) i.PeerStatus = pr.Status;
                i.PeerDisabled = disabledPeers.Contains(i.PeerUserId!.Value);
                if (peerRoles.TryGetValue(i.PeerUserId!.Value, out var labels)) i.PeerRoles = labels.ToList();
            }
        }

        var ordered = items
            .OrderByDescending(i => i.IsSticky)
            .ThenByDescending(i => i.LastMessageAt ?? DateTime.MinValue)
            .ToList();
        return Ok<IReadOnlyList<ConversationListItemDto>>(ordered);
    }

    public async Task<Result<ConversationDto>> GetByIdAsync(Guid conversationId)
    {
        var me = GetRequiredCurrentUser().Id!.Value;
        if (await GetActiveMemberAsync(conversationId, me) == null)
            return Fail<ConversationDto>("You are not a member of this conversation.", 403);

        var conv = await _conversationRepository.FindAsync(conversationId);
        if (conv == null) return Fail<ConversationDto>("Conversation not found.", 404);
        return Ok(await MapConversationAsync(conv));
    }

    public async Task<Result<int>> GetTotalUnreadAsync()
    {
        var me = GetRequiredCurrentUser().Id!.Value;
        // Hidden conversations don't contribute to the badge (they aren't in the
        // list, so a phantom count would be unactionable). Same for dissolved / deleted
        // conversations: only the conversation row is soft-deleted, the member row stays.
        var liveConversations = _conversationRepository.AsQueryable();
        var total = await _memberRepository.AsQueryable()
            .Where(m => m.UserId == me && m.RemovedAt == null && !m.IsHidden
                        && liveConversations.Any(c => c.Id == m.ConversationId))
            .SumAsync(m => m.UnreadCount);
        return Ok(total);
    }

    public async Task<Result> MarkReadAsync(Guid conversationId)
    {
        var me = GetRequiredCurrentUser().Id!.Value;
        // Use tracking load to avoid EF "already tracked" conflict when UpdateAsync is called.
        var member = await _memberRepository.AsQueryable(withTracking: true)
            .FirstOrDefaultAsync(m => m.ConversationId == conversationId && m.UserId == me && m.RemovedAt == null);
        if (member == null) return Fail("You are not a member of this conversation.", 403);

        // Nothing to do: already read with no unread → skip the write + read-receipt broadcast.
        // (The frontend re-marks-read on every open of an already-read active conversation.)
        if (member.UnreadCount == 0 && member.LastReadAt != null)
            return Ok();

        var now = DateTime.UtcNow;
        var otherMemberIds = new List<Guid>();
        await ExecuteInUnitOfWorkAsync(async ct =>
        {
            member.LastReadAt = now;
            member.UnreadCount = 0;
            await SaveMemberChangesAsync(ct);

            var others = await _memberRepository.ToListAsync(
                m => m.ConversationId == conversationId && m.UserId != me && m.RemovedAt == null, ct);
            otherMemberIds.AddRange(others.Select(o => o.UserId));
        });

        if (EventBus != null)
        {
            await EventBus.PublishAsync(new ConversationReadEvent
            {
                ConversationId = conversationId,
                UserId = me,
                ReadAt = now,
                OtherMemberIds = otherMemberIds
            });
        }
        return Ok();
    }

    public Task<Result> MuteAsync(Guid conversationId, bool muted)
        => UpdateMemberSettingsAsync(conversationId, new ConversationMemberSettingsDto { IsMuted = muted });

    public async Task<Result> UpdateMemberSettingsAsync(Guid conversationId, ConversationMemberSettingsDto settings)
    {
        Check.NotNull(settings);
        var me = GetRequiredCurrentUser().Id!.Value;
        var member = await _memberRepository.AsQueryable(withTracking: true)
            .FirstOrDefaultAsync(m => m.ConversationId == conversationId && m.UserId == me && m.RemovedAt == null);
        if (member == null) return Fail("You are not a member of this conversation.", 403);

        // Validate length before persist (config caps both at 100) so an over-length value
        // returns a clean 400 instead of surfacing as a DB error.
        var remarkTooLong = ChatFieldLimits.Exceeded(settings.Remark, ChatFieldLimits.MemberNote, "Remark");
        if (remarkTooLong != null) return Fail(remarkTooLong, 400);
        var aliasTooLong = ChatFieldLimits.Exceeded(settings.Alias, ChatFieldLimits.MemberNote, "Alias");
        if (aliasTooLong != null) return Fail(aliasTooLong, 400);

        if (settings.IsMuted.HasValue) member.IsMuted = settings.IsMuted.Value;
        if (settings.IsSticky.HasValue) member.IsSticky = settings.IsSticky.Value;
        if (settings.IsHidden.HasValue) member.IsHidden = settings.IsHidden.Value;
        if (settings.Remark != null) member.Remark = settings.Remark.Length == 0 ? null : settings.Remark;
        if (settings.Alias != null) member.Alias = settings.Alias.Length == 0 ? null : settings.Alias;

        await SaveMemberChangesAsync();
        return Ok();
    }

    public async Task<Result> DeleteForMeAsync(Guid conversationId)
    {
        var me = GetRequiredCurrentUser().Id!.Value;
        var member = await _memberRepository.AsQueryable(withTracking: true)
            .FirstOrDefaultAsync(m => m.ConversationId == conversationId && m.UserId == me && m.RemovedAt == null);
        if (member == null) return Fail("You are not a member of this conversation.", 403);

        // Per-user delete: wipe MY view of the history (ClearedAt watermark) and
        // drop the conversation from MY list. Other members keep everything. A
        // future message re-surfaces the conversation (IsHidden flips back) with
        // an empty history - the WeChat "delete chat" semantic. Shared rows are
        // never hard-deleted: groups/direct peers own the same data.
        var now = DateTime.UtcNow;
        member.IsHidden = true;
        member.ClearedAt = now;
        member.LastReadAt = now;
        member.UnreadCount = 0;
        await SaveMemberChangesAsync();
        return Ok();
    }

    public async Task<Result> ClearHistoryAsync(Guid conversationId)
    {
        var me = GetRequiredCurrentUser().Id!.Value;
        var member = await _memberRepository.AsQueryable(withTracking: true)
            .FirstOrDefaultAsync(m => m.ConversationId == conversationId && m.UserId == me && m.RemovedAt == null);
        if (member == null) return Fail("You are not a member of this conversation.", 403);

        member.ClearedAt = DateTime.UtcNow;
        await SaveMemberChangesAsync();
        return Ok();
    }

    public async Task<Result<MessageThreadDto>> SearchMessagesAsync(Guid conversationId, string keyword, MessageThreadQueryDto query)
    {
        Check.NotNullOrWhiteSpace(keyword, nameof(keyword));
        Check.NotNull(query);
        var me = GetRequiredCurrentUser().Id!.Value;
        var member = await GetActiveMemberAsync(conversationId, me);
        if (member == null)
            return Fail<MessageThreadDto>("You are not a member of this conversation.", 403);

        var limit = query.Limit <= 0 || query.Limit > 100 ? 30 : query.Limit;
        var kw = keyword.Trim().ToLower();

        DateTime? beforeAt = null;
        if (query.Before.HasValue)
            beforeAt = (await _messageRepository.FindAsync(query.Before.Value))?.SentAt;

        var myBlocks = _messageBlockRepository.AsQueryable().Where(b => b.UserId == me);

        var q = _messageRepository.AsQueryable()
            .Where(m => m.ConversationId == conversationId
                        && m.ContentType == MessageContentType.Text
                        && m.Content.ToLower().Contains(kw));
        if (member.ClearedAt.HasValue) q = q.Where(m => m.SentAt > member.ClearedAt.Value);
        q = q.Where(m => !myBlocks.Any(b => b.MessageId == m.Id));
        if (beforeAt.HasValue) q = q.Where(m => m.SentAt < beforeAt.Value);

        var page = await q.OrderByDescending(m => m.SentAt).ThenByDescending(m => m.Id).Take(limit + 1).ToListAsync();
        var hasMore = page.Count > limit;
        var slice = page.Take(limit).OrderBy(m => m.SentAt).ThenBy(m => m.Id).ToList();

        var senderIds = slice.Where(m => m.SenderId.HasValue).Select(m => m.SenderId!.Value).Distinct().ToList();
        var profiles = await _contactService.ResolveProfilesAsync(senderIds);
        var dtos = slice.Select(m =>
        {
            var dto = m.MapTo<ChatMessageDto>();
            if (m.SenderId.HasValue && profiles.TryGetValue(m.SenderId.Value, out var p)) dto.SenderName = p.Name;
            return dto;
        }).ToList();
        return Ok(new MessageThreadDto { Messages = dtos, HasMore = hasMore });
    }

    public async Task<Result> DeleteMessageAsync(Guid messageId)
    {
        var me = GetRequiredCurrentUser().Id!.Value;
        var msg = await _messageRepository.FindAsync(messageId);
        if (msg == null) return Fail("Message not found.", 404);
        if (msg.SenderId != me) return Fail("You can only delete your own messages.", 403);

        // 软删之外还要改写会话预览、通知开着会话的成员（见 ChatMessageRecall）。
        var recalled = await ExecuteInUnitOfWorkAsync(ct =>
            ChatMessageRecall.RecallAsync(msg, _messageRepository, _conversationRepository, _memberRepository, ct));
        if (EventBus != null)
            await EventBus.PublishAsync(recalled);
        return Ok();
    }
}
