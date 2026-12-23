using System.Text.Json;
using FluentValidation;
using FluentValidation.Results;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.Common.Validation;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.Communication.Helpers;
using TuteClass.Application.Services.Communication.Models;
using TuteClass.Application.Services.Communication.Validators;
using TuteClass.Application.Services.Notifications.Outbox;
using TuteClass.Domain.Entities.Communication;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.Communication;

/// <summary>
/// Communication use cases: class/direct text chat, attachments, membership, read-state, outbox dispatch.
/// </summary>
public sealed partial class CommunicationService(
    ICommunicationRepository communicationRepository,
    IUserRepository userRepository,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    IDateTime dateTime,
    IChatRealtimePublisher realtimePublisher,
    IChatAttachmentStorage chatAttachmentStorage,
    IChatFileInspector chatFileInspector,
    IOptions<ChatStorageOptions> chatStorageOptions,
    IValidator<ListChatMessagesInput> listMessagesValidator,
    IValidator<SendChatMessageInput> sendMessageValidator,
    IValidator<UpdateChatReadStateInput> updateReadStateValidator,
    IValidator<ListChatAttachmentsInput> listAttachmentsValidator,
    IValidator<ListChatLinksInput> listLinksValidator,
    ILogger<CommunicationService> logger,
    INotificationOutboxWriter notificationOutboxWriter) : ICommunicationService
{
    private const int MaxOutboxAttempts = 5;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private static readonly TimeSpan[] RetryDelays =
    [
        TimeSpan.FromSeconds(5),
        TimeSpan.FromSeconds(30),
        TimeSpan.FromMinutes(2),
        TimeSpan.FromMinutes(10),
        TimeSpan.FromMinutes(30)
    ];

    public async Task<IReadOnlyList<ChatConversationSummaryDto>> ListClassConversationsAsync(
        Guid classId,
        CancellationToken cancellationToken = default)
    {
        var user = await GetRequiredUserAsync(cancellationToken);
        var classContext = await communicationRepository.GetClassContextAsync(classId, cancellationToken)
            ?? throw new NotFoundException("Class", classId);

        if (user.TeacherProfile is not null && user.TeacherProfile.TeacherId == classContext.TeacherId)
        {
            await EnsureTeacherClassGraphAsync(classContext, cancellationToken);
            await SaveChatGraphAsync(cancellationToken);
            return await MapClassConversationsAsync(classContext, user.UserId, isTeacher: true, cancellationToken);
        }

        if (user.StudentProfile is null)
        {
            throw new NotFoundException("Class", classId);
        }

        var enrollment = await communicationRepository.GetEnrollmentContextAsync(
            classId,
            user.StudentProfile.StudentId,
            cancellationToken);
        if (enrollment is null
            || string.Equals(enrollment.Status, ClassStudentStatus.Pending.ToString(), StringComparison.Ordinal)
            || string.Equals(enrollment.Status, ClassStudentStatus.Rejected.ToString(), StringComparison.Ordinal))
        {
            throw new NotFoundException("Class", classId);
        }

        if (ChatMembershipRules.EnrollmentIsActive(enrollment.Status))
        {
            await EnsureStudentClassGraphAsync(classContext, enrollment.StudentUserId, enrollment.ClassStudentId, cancellationToken);
            await SaveChatGraphAsync(cancellationToken);
        }

        var items = await MapClassConversationsAsync(classContext, user.UserId, isTeacher: false, cancellationToken);
        if (items.Count == 0)
        {
            throw new NotFoundException("Class", classId);
        }

        return items;
    }

    public async Task<ChatMessageListDto> ListMessagesAsync(
        ListChatMessagesInput input,
        CancellationToken cancellationToken = default)
    {
        await listMessagesValidator.ValidateAndThrowAppAsync(input, cancellationToken);
        var userId = await GetRequiredUserIdAsync();
        var access = await RequireReadableConversationAsync(input.ConversationId, userId, cancellationToken);
        var limit = input.Limit ?? ListChatMessagesInputValidator.DefaultLimit;

        var raw = await communicationRepository.ListMessagesAsync(
            input.ConversationId,
            input.BeforeSequence,
            input.AfterSequence,
            limit,
            cancellationToken);

        var hiddenIds = await communicationRepository.ListHiddenMessageIdsAsync(
            input.ConversationId,
            userId,
            cancellationToken);
        var pinnedIds = await ListPinnedMessageIdsAsync(input.ConversationId, cancellationToken);
        var canSend = ChatMembershipRules.HasOpenPeriod(access.Periods)
            && ChatMembershipRules.ClassAllowsSend(access.ClassContext.Status);

        var visible = raw
            .Where(message =>
                ChatMembershipRules.IsSequenceVisible(access.Periods, message.Sequence)
                && !hiddenIds.Contains(message.MessageId))
            .ToList();

        var directory = await communicationRepository.GetUserDirectoryAsync(
            CollectDirectoryIds(visible),
            cancellationToken);

        var items = visible
            .Select(message => MapMessage(message, directory, userId, canSend, hiddenIds, access.Periods, pinnedIds))
            .ToList();
        var hasMore = raw.Count == limit;
        long? nextBefore = hasMore && items.Count > 0 && !input.AfterSequence.HasValue
            ? items[0].Sequence
            : null;

        logger.LogInformation(
            "Chat messages listed; UserId={UserId}, ConversationId={ConversationId}, Count={Count}",
            userId,
            input.ConversationId,
            items.Count);

        return new ChatMessageListDto(items, hasMore, nextBefore);
    }

    public async Task<ChatMessageDto> SendMessageAsync(
        SendChatMessageInput input,
        CancellationToken cancellationToken = default)
    {
        await sendMessageValidator.ValidateAndThrowAppAsync(input, cancellationToken);
        var user = await GetRequiredUserAsync(cancellationToken);
        var attachmentIds = (input.AttachmentIds ?? [])
            .Where(id => id != Guid.Empty)
            .Distinct()
            .ToList();
        var parts = ChatContentParts.Normalize(input.ContentParts, input.Text);
        var namedMentionIds = ChatContentParts.MentionUserIds(parts);
        if (namedMentionIds.Contains(user.UserId))
        {
            throw new Common.Exceptions.ValidationException(
            [
                new ValidationFailure(
                    nameof(SendChatMessageInput.ContentParts),
                    "You cannot mention yourself.")
            ]);
        }

        var mentionDirectory = namedMentionIds.Count == 0
            ? new Dictionary<Guid, (string FullName, string RoleName)>()
            : await communicationRepository.GetUserDirectoryAsync(namedMentionIds, cancellationToken);
        var text = ChatContentParts.RenderPlainText(parts, mentionDirectory);
        if (text is { Length: > SendChatMessageInputValidator.MaxTextLength })
        {
            throw new Common.Exceptions.ValidationException(
            [
                new ValidationFailure(
                    nameof(SendChatMessageInput.Text),
                    $"Message text must be {SendChatMessageInputValidator.MaxTextLength} characters or fewer.")
            ]);
        }

        if (string.IsNullOrWhiteSpace(text) && attachmentIds.Count == 0)
        {
            throw new Common.Exceptions.ValidationException(
            [
                new ValidationFailure(
                    nameof(SendChatMessageInput.Text),
                    "Message text or attachments are required.")
            ]);
        }

        var contentPartsJson = ChatContentParts.Serialize(parts);

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        var conversation = await communicationRepository.GetConversationForUpdateAsync(
            input.ConversationId,
            cancellationToken)
            ?? throw new NotFoundException("Chat conversation", input.ConversationId);

        var existing = await communicationRepository.GetMessageByClientIdAsync(
            conversation.ConversationId,
            user.UserId,
            input.ClientMessageId,
            cancellationToken);
        if (existing is not null)
        {
            EnsureSameClientPayload(existing, text, attachmentIds, contentPartsJson, input.ReplyToMessageId);
            await transaction.CommitAsync(cancellationToken);
        return await MapPersistedMessageAsync(existing, user.UserId, canSend: true, cancellationToken);
        }

        var access = await RequireSendableConversationAsync(conversation, user, cancellationToken);
        var mentionTargets = namedMentionIds.ToHashSet();
        if (ChatContentParts.HasMentionAll(parts))
        {
            if (!string.Equals(conversation.Kind, ChatConversationKind.Class.ToString(), StringComparison.Ordinal))
            {
                throw new ConflictException(
                    "Mentioning everyone is only available in class conversations.",
                    "Chat.MentionAllNotAllowed");
            }

            var eligible = await GetEligibleMentionUserIdsAsync(conversation, access.ClassContext, cancellationToken);
            eligible.Remove(user.UserId);
            foreach (var eligibleUserId in eligible)
            {
                mentionTargets.Add(eligibleUserId);
            }
        }

        await EnsureMentionsAllowedAsync(conversation, access, user.UserId, mentionTargets, cancellationToken);
        ChatMessage? replySource = null;
        if (input.ReplyToMessageId is Guid replyToId)
        {
            replySource = await RequireReplySourceAsync(
                conversation,
                access,
                user.UserId,
                replyToId,
                cancellationToken);
        }

        conversation.LastSequence += 1;
        var now = dateTime.UtcNow;
        var message = new ChatMessage
        {
            ConversationId = conversation.ConversationId,
            Sequence = conversation.LastSequence,
            SenderUserId = user.UserId,
            ClientMessageId = input.ClientMessageId,
            Text = text,
            ContentParts = contentPartsJson,
            ReplyToMessageId = replySource?.MessageId,
            Kind = ChatMessageKind.User.ToString(),
            SentAt = now
        };
        await communicationRepository.AddMessageAsync(message, cancellationToken);
        await PersistMessageLinksAsync(message, cancellationToken);
        foreach (var mentionedUserId in mentionTargets)
        {
            await communicationRepository.AddMentionAsync(
                new ChatMessageMention
                {
                    MessageId = message.MessageId,
                    MentionedUserId = mentionedUserId
                },
                cancellationToken);
        }

        if (mentionTargets.Count > 0)
        {
            await notificationOutboxWriter.EnqueueAsync(
                NotificationEvents.ChatMentioned(
                    message.MessageId,
                    conversation.ConversationId,
                    conversation.ClassId,
                    access.ClassContext.ClassName,
                    user.FullName,
                    text,
                    mentionTargets.ToList()),
                cancellationToken);
        }

        await AttachReadyFilesAsync(conversation.ConversationId, message, user.UserId, attachmentIds, cancellationToken);
        message.ReplyToMessage = replySource;

        var recipients = access.AllPeriods
            .GroupBy(period => period.UserId)
            .Where(group => ChatMembershipRules.CanRead(group))
            .Select(group => group.Key)
            .ToList();
        await EnqueueOutboxAsync(
            conversation.ConversationId,
            ChatOutboxEventTypes.MessageCreated,
            $"chat:message:{conversation.ConversationId}:{input.ClientMessageId:D}",
            recipients,
            cancellationToken,
            latestSequence: message.Sequence,
            messageId: message.MessageId);

        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (ConflictException exception) when (exception.Code is "Chat.DuplicateClientMessage")
        {
            await transaction.RollbackAsync(cancellationToken);
            var duplicate = await communicationRepository.GetMessageByClientIdAsync(
                conversation.ConversationId,
                user.UserId,
                input.ClientMessageId,
                cancellationToken);
            if (duplicate is null)
            {
                throw;
            }

            EnsureSameClientPayload(duplicate, text, attachmentIds, contentPartsJson, input.ReplyToMessageId);
            return await MapPersistedMessageAsync(duplicate, user.UserId, canSend: true, cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);

        logger.LogInformation(
            "Chat message sent; UserId={UserId}, ConversationId={ConversationId}, MessageId={MessageId}, Sequence={Sequence}",
            user.UserId,
            conversation.ConversationId,
            message.MessageId,
            message.Sequence);

        message.Sender = user;
        return await MapPersistedMessageAsync(message, user.UserId, canSend: true, cancellationToken);
    }

    public async Task<ChatReadStateDto> UpdateReadStateAsync(
        UpdateChatReadStateInput input,
        CancellationToken cancellationToken = default)
    {
        await updateReadStateValidator.ValidateAndThrowAppAsync(input, cancellationToken);
        var userId = await GetRequiredUserIdAsync();
        var access = await RequireReadableConversationAsync(input.ConversationId, userId, cancellationToken);
        var maxVisible = ChatMembershipRules.MaxVisibleSequence(access.Periods, access.Conversation.LastSequence);
        var requested = Math.Min(input.LastReadSequence, maxVisible);

        var state = await communicationRepository.GetReadStateAsync(input.ConversationId, userId, cancellationToken);
        var previous = state?.LastReadSequence ?? 0;
        if (state is null)
        {
            state = new ChatReadState
            {
                ConversationId = input.ConversationId,
                UserId = userId,
                LastReadSequence = requested
            };
            await communicationRepository.AddReadStateAsync(state, cancellationToken);
        }
        else if (requested > state.LastReadSequence)
        {
            state.LastReadSequence = requested;
        }

        if (state.LastReadSequence > previous)
        {
            await EnqueueOutboxAsync(
                input.ConversationId,
                ChatOutboxEventTypes.ReadStateUpdated,
                $"chat:read:{input.ConversationId}:{userId:D}:{state.LastReadSequence}",
                [userId],
                cancellationToken);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);

        logger.LogInformation(
            "Chat read-state updated; UserId={UserId}, ConversationId={ConversationId}, LastReadSequence={LastReadSequence}",
            userId,
            input.ConversationId,
            state.LastReadSequence);

        return new ChatReadStateDto(input.ConversationId, state.LastReadSequence);
    }

    public async Task OnStudentBecameActiveAsync(
        Guid classId,
        Guid studentUserId,
        Guid classStudentId,
        CancellationToken cancellationToken = default)
    {
        var classContext = await communicationRepository.GetClassContextAsync(classId, cancellationToken);
        if (classContext is null)
        {
            return;
        }

        await EnsureStudentClassGraphAsync(classContext, studentUserId, classStudentId, cancellationToken);
        await EnqueueAccessChangedForStudentAsync(classContext, studentUserId, cancellationToken);
    }

    public Task OnStudentRemovedAsync(
        Guid classId,
        Guid studentUserId,
        CancellationToken cancellationToken = default)
    {
        return CloseStudentMembershipAsync(
            classId,
            studentUserId,
            ChatExitReason.Removed.ToString(),
            revokeHistory: true,
            cancellationToken);
    }

    public Task OnStudentLeftAsync(
        Guid classId,
        Guid studentUserId,
        CancellationToken cancellationToken = default)
    {
        return CloseStudentMembershipAsync(
            classId,
            studentUserId,
            ChatExitReason.Left.ToString(),
            revokeHistory: false,
            cancellationToken);
    }

    public async Task OnStudentTransferredAsync(
        Guid sourceClassId,
        Guid targetClassId,
        Guid studentUserId,
        Guid targetClassStudentId,
        CancellationToken cancellationToken = default)
    {
        var source = await communicationRepository.GetClassContextAsync(sourceClassId, cancellationToken);
        var target = await communicationRepository.GetClassContextAsync(targetClassId, cancellationToken);
        if (source is null || target is null)
        {
            return;
        }

        await CloseStudentConversationsAsync(
            source,
            studentUserId,
            ChatExitReason.Transferred.ToString(),
            revokeHistory: false,
            cancellationToken);
        await EnsureStudentClassGraphAsync(target, studentUserId, targetClassStudentId, cancellationToken);
        await EnqueueAccessChangedForStudentAsync(source, studentUserId, cancellationToken);
        await EnqueueAccessChangedForStudentAsync(target, studentUserId, cancellationToken);
    }

    public async Task ReconcileChatMembershipAsync(CancellationToken cancellationToken = default)
    {
        var classConversations = await communicationRepository.ListClassKindConversationsAsync(50, cancellationToken);
        var repairedUserIds = new HashSet<Guid>();

        foreach (var classConversation in classConversations)
        {
            var classContext = await communicationRepository.GetClassContextAsync(
                classConversation.ClassId,
                cancellationToken);
            if (classContext is null)
            {
                continue;
            }

            var activeStudents = await communicationRepository.GetActiveStudentsAsync(
                classContext.ClassId,
                cancellationToken);
            var activeStudentUserIds = activeStudents.Select(student => student.UserId).ToHashSet();

            await EnsureOpenPeriodAsync(classConversation, classContext.TeacherUserId, classStudentId: null, cancellationToken);
            foreach (var student in activeStudents)
            {
                await EnsureStudentClassGraphAsync(
                    classContext,
                    student.UserId,
                    student.ClassStudentId,
                    cancellationToken);
            }

            var conversations = await communicationRepository.GetConversationsForClassAsync(
                classContext.ClassId,
                cancellationToken);
            foreach (var conversation in conversations)
            {
                await CloseStaleStudentOpenPeriodsAsync(
                    conversation,
                    classContext.TeacherUserId,
                    activeStudentUserIds,
                    repairedUserIds,
                    cancellationToken);
            }
        }

        if (classConversations.Count > 0)
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }

        logger.LogInformation(
            "Chat membership reconciled; ClassConversations={ClassConversations}, RepairedUsers={RepairedUsers}",
            classConversations.Count,
            repairedUserIds.Count);
    }

    public async Task ProcessChatOutboxAsync(
        Guid chatOutboxId,
        Guid claimId,
        CancellationToken cancellationToken = default)
    {
        var item = await communicationRepository.GetOwnedOutboxAsync(chatOutboxId, claimId, cancellationToken);
        if (item is null)
        {
            return;
        }

        try
        {
            var recipientIds = JsonSerializer.Deserialize<List<Guid>>(item.RecipientUserIdsJson, JsonOptions) ?? [];
            var payload = JsonSerializer.Deserialize<ChatOutboxPayload>(item.PayloadJson, JsonOptions)
                ?? new ChatOutboxPayload(null, null);
            foreach (var userId in recipientIds.Distinct())
            {
                if (string.Equals(item.EventType, ChatOutboxEventTypes.ReadStateUpdated, StringComparison.Ordinal))
                {
                    await realtimePublisher.PublishChatReadChangedAsync(userId, item.EventId, cancellationToken);
                }
                else
                {
                    await realtimePublisher.PublishChatChangedAsync(
                        userId,
                        new ChatChangedNotification(
                            item.EventId,
                            item.ConversationId,
                            ToChangeType(item.EventType),
                            payload.LatestSequence,
                            payload.MessageId),
                        cancellationToken);
                }
            }

            item.MarkCompleted(claimId, dateTime.UtcNow);
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            var errorCode = exception.GetType().Name;
            if (errorCode.Length > 80)
            {
                errorCode = errorCode[..80];
            }

            logger.LogError(
                exception,
                "Chat outbox processing failed; OutboxId={OutboxId}, EventType={EventType}, ErrorCode={ErrorCode}",
                item.ChatOutboxId,
                item.EventType,
                errorCode);

            var delayIndex = Math.Clamp(item.AttemptCount, 0, RetryDelays.Length - 1);
            var jitter = TimeSpan.FromMilliseconds(Random.Shared.Next(0, 1500));
            item.MarkRetryOrFailed(
                claimId,
                errorCode,
                dateTime.UtcNow,
                RetryDelays[delayIndex] + jitter,
                MaxOutboxAttempts);
            await unitOfWork.SaveChangesAsync(CancellationToken.None);
        }
    }

    private async Task EnsureTeacherClassGraphAsync(
        ChatClassContext classContext,
        CancellationToken cancellationToken)
    {
        var classConversation = await EnsureClassConversationAsync(classContext.ClassId, cancellationToken);
        await EnsureOpenPeriodAsync(classConversation, classContext.TeacherUserId, classStudentId: null, cancellationToken);

        var students = await communicationRepository.GetActiveStudentsAsync(classContext.ClassId, cancellationToken);
        foreach (var student in students)
        {
            var direct = await EnsureDirectConversationAsync(
                classContext.ClassId,
                classContext.TeacherUserId,
                student.UserId,
                cancellationToken);
            await EnsureOpenPeriodAsync(direct, classContext.TeacherUserId, classStudentId: null, cancellationToken);
            await EnsureOpenPeriodAsync(direct, student.UserId, student.ClassStudentId, cancellationToken);
            await EnsureOpenPeriodAsync(classConversation, student.UserId, student.ClassStudentId, cancellationToken);
        }
    }

    private async Task EnsureStudentClassGraphAsync(
        ChatClassContext classContext,
        Guid studentUserId,
        Guid classStudentId,
        CancellationToken cancellationToken)
    {
        var classConversation = await EnsureClassConversationAsync(classContext.ClassId, cancellationToken);
        await EnsureOpenPeriodAsync(classConversation, classContext.TeacherUserId, classStudentId: null, cancellationToken);
        await EnsureOpenPeriodAsync(classConversation, studentUserId, classStudentId, cancellationToken);

        var direct = await EnsureDirectConversationAsync(
            classContext.ClassId,
            classContext.TeacherUserId,
            studentUserId,
            cancellationToken);
        await EnsureOpenPeriodAsync(direct, classContext.TeacherUserId, classStudentId: null, cancellationToken);
        await EnsureOpenPeriodAsync(direct, studentUserId, classStudentId, cancellationToken);
    }

    private async Task<ChatConversation> EnsureClassConversationAsync(
        Guid classId,
        CancellationToken cancellationToken)
    {
        var existing = await communicationRepository.GetClassConversationAsync(classId, cancellationToken);
        if (existing is not null)
        {
            return existing;
        }

        var created = new ChatConversation
        {
            ClassId = classId,
            Kind = ChatConversationKind.Class.ToString(),
            Status = ChatConversationStatus.Open.ToString(),
            LastSequence = 0
        };
        await communicationRepository.AddConversationAsync(created, cancellationToken);
        return created;
    }

    private async Task<ChatConversation> EnsureDirectConversationAsync(
        Guid classId,
        Guid teacherUserId,
        Guid studentUserId,
        CancellationToken cancellationToken)
    {
        var existing = await communicationRepository.GetDirectConversationAsync(
            classId,
            teacherUserId,
            studentUserId,
            cancellationToken);
        if (existing is not null)
        {
            return existing;
        }

        var created = new ChatConversation
        {
            ClassId = classId,
            Kind = ChatConversationKind.Direct.ToString(),
            TeacherUserId = teacherUserId,
            StudentUserId = studentUserId,
            Status = ChatConversationStatus.Open.ToString(),
            LastSequence = 0
        };
        await communicationRepository.AddConversationAsync(created, cancellationToken);
        return created;
    }

    private async Task EnsureOpenPeriodAsync(
        ChatConversation conversation,
        Guid userId,
        Guid? classStudentId,
        CancellationToken cancellationToken)
    {
        var locked = await LockConversationAsync(conversation, cancellationToken);
        var periods = await communicationRepository.GetPeriodsForUserAsync(
            locked.ConversationId,
            userId,
            cancellationToken);
        if (ChatMembershipRules.HasOpenPeriod(periods))
        {
            return;
        }

        var startSequence = locked.LastSequence + 1;
        if (startSequence < 1)
        {
            startSequence = 1;
        }

        await communicationRepository.AddPeriodAsync(
            new ChatMembershipPeriod
            {
                ConversationId = locked.ConversationId,
                UserId = userId,
                ClassStudentId = classStudentId,
                StartSequence = startSequence,
                JoinedAt = dateTime.UtcNow
            },
            cancellationToken);
    }

    private async Task CloseOpenPeriodsAsync(
        ChatConversation conversation,
        Guid userId,
        string exitReason,
        bool revokeHistory,
        CancellationToken cancellationToken)
    {
        var locked = await LockConversationAsync(conversation, cancellationToken);
        var periods = await communicationRepository.GetPeriodsForUserAsync(
            locked.ConversationId,
            userId,
            cancellationToken);
        var now = dateTime.UtcNow;
        foreach (var period in periods.Where(item => item.EndSequence is null))
        {
            period.EndSequence = locked.LastSequence + 1;
            period.ExitedAt = now;
            period.ExitReason = exitReason;
            if (revokeHistory)
            {
                period.HistoryRevokedAt = now;
            }
        }
    }

    private async Task CloseStudentMembershipAsync(
        Guid classId,
        Guid studentUserId,
        string exitReason,
        bool revokeHistory,
        CancellationToken cancellationToken)
    {
        var classContext = await communicationRepository.GetClassContextAsync(classId, cancellationToken);
        if (classContext is null)
        {
            return;
        }

        await CloseStudentConversationsAsync(
            classContext,
            studentUserId,
            exitReason,
            revokeHistory,
            cancellationToken);
        await EnqueueAccessChangedForStudentAsync(classContext, studentUserId, cancellationToken);
    }

    private async Task CloseStudentConversationsAsync(
        ChatClassContext classContext,
        Guid studentUserId,
        string exitReason,
        bool revokeHistory,
        CancellationToken cancellationToken)
    {
        var classConversation = await communicationRepository.GetClassConversationAsync(
            classContext.ClassId,
            cancellationToken);
        var direct = await communicationRepository.GetDirectConversationAsync(
            classContext.ClassId,
            classContext.TeacherUserId,
            studentUserId,
            cancellationToken);

        if (classConversation is not null)
        {
            await CloseOpenPeriodsAsync(
                classConversation,
                studentUserId,
                exitReason,
                revokeHistory,
                cancellationToken);
        }

        if (direct is not null)
        {
            await CloseOpenPeriodsAsync(
                direct,
                studentUserId,
                exitReason,
                revokeHistory,
                cancellationToken);
        }
    }

    private async Task CloseStaleStudentOpenPeriodsAsync(
        ChatConversation conversation,
        Guid teacherUserId,
        IReadOnlySet<Guid> activeStudentUserIds,
        HashSet<Guid> repairedUserIds,
        CancellationToken cancellationToken)
    {
        var locked = await LockConversationAsync(conversation, cancellationToken);
        var periods = await communicationRepository.GetPeriodsAsync(locked.ConversationId, cancellationToken);
        var now = dateTime.UtcNow;
        foreach (var period in periods.Where(item => item.EndSequence is null))
        {
            if (period.UserId == teacherUserId || activeStudentUserIds.Contains(period.UserId))
            {
                continue;
            }

            period.EndSequence = locked.LastSequence + 1;
            period.ExitedAt = now;
            repairedUserIds.Add(period.UserId);
        }
    }

    private async Task<ChatConversation> LockConversationAsync(
        ChatConversation conversation,
        CancellationToken cancellationToken)
    {
        var locked = await communicationRepository.GetConversationForUpdateAsync(
            conversation.ConversationId,
            cancellationToken);
        return locked ?? conversation;
    }

    private async Task<IReadOnlyList<ChatConversationSummaryDto>> MapClassConversationsAsync(
        ChatClassContext classContext,
        Guid viewerUserId,
        bool isTeacher,
        CancellationToken cancellationToken)
    {
        var conversations = await communicationRepository.GetConversationsForClassAsync(
            classContext.ClassId,
            cancellationToken);
        var activeStudents = await communicationRepository.GetActiveStudentsAsync(
            classContext.ClassId,
            cancellationToken);
        var activeByUserId = activeStudents
            .GroupBy(student => student.UserId)
            .ToDictionary(group => group.Key, group => group.First());
        var result = new List<ChatConversationSummaryDto>();

        foreach (var conversation in conversations)
        {
            var periods = await communicationRepository.GetPeriodsAsync(conversation.ConversationId, cancellationToken);
            var viewerPeriods = periods.Where(period => period.UserId == viewerUserId).ToList();
            if (!ChatMembershipRules.CanRead(viewerPeriods))
            {
                continue;
            }

            var enrollmentActive = !isTeacher && activeByUserId.ContainsKey(viewerUserId);
            var studentStillActive = conversation.Kind == ChatConversationKind.Class.ToString()
                || (conversation.StudentUserId is Guid studentUserId && activeByUserId.ContainsKey(studentUserId));
            var canSend = ChatMembershipRules.ClassAllowsSend(classContext.Status)
                && ChatMembershipRules.HasOpenPeriod(viewerPeriods)
                && (isTeacher || enrollmentActive)
                && studentStillActive;

            var readState = await communicationRepository.GetReadStateAsync(
                conversation.ConversationId,
                viewerUserId,
                cancellationToken);
            var lastRead = readState?.LastReadSequence ?? 0;
            var unreadSequences = await communicationRepository.ListUnreadSequencesAsync(
                conversation.ConversationId,
                viewerUserId,
                lastRead,
                cancellationToken);
            var unreadCount = unreadSequences.Count(sequence =>
                ChatMembershipRules.IsSequenceVisible(viewerPeriods, sequence));

            var lastMessage = await communicationRepository.GetLastVisibleUserMessageAsync(
                conversation.ConversationId,
                viewerUserId,
                cancellationToken);
            if (lastMessage is not null
                && !ChatMembershipRules.IsSequenceVisible(viewerPeriods, lastMessage.Sequence))
            {
                lastMessage = null;
            }

            Guid? peerUserId = null;
            string? peerDisplayName = null;
            string? peerAvatarUrl = null;
            Guid? peerStudentId = null;
            if (conversation.Kind == ChatConversationKind.Direct.ToString())
            {
                peerUserId = isTeacher ? conversation.StudentUserId : conversation.TeacherUserId;
                if (isTeacher && conversation.StudentUserId is Guid directStudent
                    && activeByUserId.TryGetValue(directStudent, out var student))
                {
                    peerDisplayName = student.DisplayName;
                    peerAvatarUrl = student.AvatarUrl;
                    peerStudentId = student.StudentId;
                }
                else if (!isTeacher)
                {
                    peerDisplayName = classContext.TeacherDisplayName;
                    peerAvatarUrl = classContext.TeacherAvatarUrl;
                }
                else if (conversation.StudentUserId is Guid leftoverStudent)
                {
                    var directory = await communicationRepository.GetUserDirectoryAsync(
                        [leftoverStudent],
                        cancellationToken);
                    if (directory.TryGetValue(leftoverStudent, out var info))
                    {
                        peerDisplayName = info.FullName;
                    }
                }
            }

            result.Add(new ChatConversationSummaryDto(
                conversation.ConversationId,
                conversation.ClassId,
                conversation.Kind,
                conversation.Status,
                canSend ? ChatAccessStates.Active : ChatAccessStates.ReadOnly,
                canSend,
                CanRead: true,
                unreadCount,
                conversation.LastSequence,
                PreviewText(lastMessage),
                lastMessage?.SentAt,
                peerUserId,
                peerDisplayName,
                peerAvatarUrl,
                peerStudentId,
                conversation.Kind == ChatConversationKind.Class.ToString()
                    ? activeStudents.Count + 1
                    : null));
        }

        return result
            .OrderBy(item => item.Kind == ChatConversationKind.Class.ToString() ? 0 : 1)
            .ThenBy(item => item.PeerDisplayName)
            .ToList();
    }

    private async Task<ConversationAccess> RequireReadableConversationAsync(
        Guid conversationId,
        Guid userId,
        CancellationToken cancellationToken)
    {
        var conversation = await communicationRepository.GetConversationByIdAsync(conversationId, cancellationToken)
            ?? throw new NotFoundException("Chat conversation", conversationId);
        var classContext = await communicationRepository.GetClassContextAsync(conversation.ClassId, cancellationToken)
            ?? throw new NotFoundException("Chat conversation", conversationId);
        await EnsureConversationScopedToUserAsync(classContext, conversation, userId, cancellationToken);

        var periods = await communicationRepository.GetPeriodsForUserAsync(conversationId, userId, cancellationToken);
        if (!ChatMembershipRules.CanRead(periods))
        {
            throw new NotFoundException("Chat conversation", conversationId);
        }

        var allPeriods = await communicationRepository.GetPeriodsAsync(conversationId, cancellationToken);
        return new ConversationAccess(conversation, classContext, periods, allPeriods);
    }

    private async Task<ConversationAccess> RequireSendableConversationAsync(
        ChatConversation conversation,
        User user,
        CancellationToken cancellationToken)
    {
        var classContext = await communicationRepository.GetClassContextAsync(conversation.ClassId, cancellationToken)
            ?? throw new NotFoundException("Chat conversation", conversation.ConversationId);
        await EnsureConversationScopedToUserAsync(classContext, conversation, user.UserId, cancellationToken);

        var periods = await communicationRepository.GetPeriodsForUserAsync(
            conversation.ConversationId,
            user.UserId,
            cancellationToken);
        if (!ChatMembershipRules.HasOpenPeriod(periods) || !ChatMembershipRules.ClassAllowsSend(classContext.Status))
        {
            throw new NotFoundException("Chat conversation", conversation.ConversationId);
        }

        var isTeacherOwner = user.TeacherProfile is not null
            && user.TeacherProfile.TeacherId == classContext.TeacherId;
        if (!isTeacherOwner)
        {
            if (user.StudentProfile is null)
            {
                throw new NotFoundException("Chat conversation", conversation.ConversationId);
            }

            var enrollment = await communicationRepository.GetEnrollmentContextAsync(
                conversation.ClassId,
                user.StudentProfile.StudentId,
                cancellationToken);
            if (enrollment is null || !ChatMembershipRules.EnrollmentIsActive(enrollment.Status))
            {
                throw new NotFoundException("Chat conversation", conversation.ConversationId);
            }
        }

        if (conversation.Kind == ChatConversationKind.Direct.ToString()
            && conversation.StudentUserId is Guid studentUserId)
        {
            var activeStudents = await communicationRepository.GetActiveStudentsAsync(
                conversation.ClassId,
                cancellationToken);
            if (activeStudents.All(student => student.UserId != studentUserId))
            {
                throw new NotFoundException("Chat conversation", conversation.ConversationId);
            }
        }

        var allPeriods = await communicationRepository.GetPeriodsAsync(conversation.ConversationId, cancellationToken);
        return new ConversationAccess(conversation, classContext, periods, allPeriods);
    }

    private async Task EnsureConversationScopedToUserAsync(
        ChatClassContext classContext,
        ChatConversation conversation,
        Guid userId,
        CancellationToken cancellationToken)
    {
        var user = await userRepository.GetByIdWithProfilesAsync(userId, asNoTracking: true, cancellationToken)
            ?? throw new NotFoundException("User", userId);

        if (user.TeacherProfile is not null && user.TeacherProfile.TeacherId == classContext.TeacherId)
        {
            return;
        }

        if (user.StudentProfile is null)
        {
            throw new NotFoundException("Chat conversation", conversation.ConversationId);
        }

        if (conversation.Kind == ChatConversationKind.Direct.ToString()
            && conversation.StudentUserId != userId
            && conversation.TeacherUserId != userId)
        {
            throw new NotFoundException("Chat conversation", conversation.ConversationId);
        }
    }

    private async Task EnqueueAccessChangedForStudentAsync(
        ChatClassContext classContext,
        Guid studentUserId,
        CancellationToken cancellationToken)
    {
        var classConversation = await communicationRepository.GetClassConversationAsync(
            classContext.ClassId,
            cancellationToken);
        if (classConversation is not null)
        {
            await EnqueueOutboxAsync(
                classConversation.ConversationId,
                ChatOutboxEventTypes.AccessChanged,
                $"chat:access:{classConversation.ConversationId}:{studentUserId:D}:{dateTime.UtcNow.Ticks}",
                [classContext.TeacherUserId, studentUserId],
                cancellationToken);
        }

        var direct = await communicationRepository.GetDirectConversationAsync(
            classContext.ClassId,
            classContext.TeacherUserId,
            studentUserId,
            cancellationToken);
        if (direct is not null)
        {
            await EnqueueOutboxAsync(
                direct.ConversationId,
                ChatOutboxEventTypes.AccessChanged,
                $"chat:access:{direct.ConversationId}:{studentUserId:D}:{dateTime.UtcNow.Ticks}",
                [classContext.TeacherUserId, studentUserId],
                cancellationToken);
        }
    }

    private async Task SaveChatGraphAsync(CancellationToken cancellationToken)
    {
        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (ConflictException exception) when (
            exception.Code is "Chat.DuplicateConversation" or "Chat.DuplicateMembership")
        {
            unitOfWork.ClearTrackedChanges();
            logger.LogWarning(
                "Chat graph save collided; mapping persisted rows. Code={Code}",
                exception.Code);
        }
    }

    private async Task EnqueueOutboxAsync(
        Guid conversationId,
        string eventType,
        string operationKey,
        IReadOnlyCollection<Guid> recipientUserIds,
        CancellationToken cancellationToken,
        long? latestSequence = null,
        Guid? messageId = null)
    {
        if (recipientUserIds.Count == 0)
        {
            return;
        }

        await communicationRepository.AddOutboxAsync(
            new ChatOutbox
            {
                ConversationId = conversationId,
                EventType = eventType,
                SchemaVersion = 2,
                OperationKey = operationKey.Length > 200 ? operationKey[..200] : operationKey,
                RecipientUserIdsJson = JsonSerializer.Serialize(recipientUserIds.Distinct(), JsonOptions),
                PayloadJson = JsonSerializer.Serialize(new ChatOutboxPayload(latestSequence, messageId), JsonOptions),
                OccurredAt = dateTime.UtcNow
            },
            cancellationToken);
    }

    private static string ToChangeType(string eventType)
        => eventType switch
        {
            ChatOutboxEventTypes.MessageCreated => "message-created",
            ChatOutboxEventTypes.MessageRecalled => "message-recalled",
            ChatOutboxEventTypes.ReactionChanged => "reaction-changed",
            ChatOutboxEventTypes.MessageHiddenForMe => "message-hidden-for-me",
            ChatOutboxEventTypes.AccessChanged => "access-changed",
            ChatOutboxEventTypes.MessagePinned => "message-pinned",
            ChatOutboxEventTypes.MessageUnpinned => "message-unpinned",
            _ => eventType
        };

    private sealed record ChatOutboxPayload(long? LatestSequence, Guid? MessageId);

    private async Task<User> GetRequiredUserAsync(CancellationToken cancellationToken)
    {
        var userId = await GetRequiredUserIdAsync();
        return await userRepository.GetByIdWithProfilesAsync(userId, asNoTracking: true, cancellationToken)
            ?? throw new NotFoundException("User", userId);
    }

    private Task<Guid> GetRequiredUserIdAsync()
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
        {
            throw new UnauthorizedException();
        }

        return Task.FromResult(currentUser.UserId.Value);
    }

    private async Task<ChatMessageDto> MapPersistedMessageAsync(
        ChatMessage message,
        Guid viewerUserId,
        bool canSend,
        CancellationToken cancellationToken)
    {
        var hiddenIds = await communicationRepository.ListHiddenMessageIdsAsync(
            message.ConversationId,
            viewerUserId,
            cancellationToken);
        var periods = await communicationRepository.GetPeriodsForUserAsync(
            message.ConversationId,
            viewerUserId,
            cancellationToken) ?? [];
        var directory = await communicationRepository.GetUserDirectoryAsync(
            CollectDirectoryIds([message]),
            cancellationToken);
        var pinnedIds = await ListPinnedMessageIdsAsync(message.ConversationId, cancellationToken);
        return MapMessage(message, directory, viewerUserId, canSend, hiddenIds, periods, pinnedIds);
    }

    private static void EnsureSameClientPayload(
        ChatMessage existing,
        string? text,
        IReadOnlyList<Guid> attachmentIds,
        string? contentPartsJson,
        Guid? replyToMessageId)
    {
        var existingIds = existing.Attachments
            .Select(item => item.AttachmentId)
            .OrderBy(id => id)
            .ToList();
        var requestedIds = attachmentIds.OrderBy(id => id).ToList();
        if (!string.Equals(existing.Text, text, StringComparison.Ordinal)
            || existing.ReplyToMessageId != replyToMessageId
            || !existingIds.SequenceEqual(requestedIds)
            || !SameContentParts(existing.ContentParts, contentPartsJson, existing.Text))
        {
            throw new ConflictException(
                "A message with this client id already exists with different content.",
                "Chat.ClientMessageConflict");
        }
    }

    /// <summary>
    /// ContentParts is stored as jsonb, so PostgreSQL hands it back re-formatted (key order,
    /// whitespace). Compare both sides in one canonical form, not as raw strings, or a client retry
    /// of the very same message is rejected as a conflict.
    /// </summary>
    private static bool SameContentParts(string? stored, string? incoming, string? text)
    {
        if (string.Equals(stored, incoming, StringComparison.Ordinal))
        {
            return true;
        }

        var storedCanonical = stored is null
            ? string.IsNullOrWhiteSpace(text)
                ? null
                : ChatContentParts.Serialize([new ChatContentPartDto(ChatContentParts.TextType, text, null)])
            : Canonicalize(stored);
        var incomingCanonical = incoming is null ? null : Canonicalize(incoming);
        return string.Equals(storedCanonical, incomingCanonical, StringComparison.Ordinal);

        static string? Canonicalize(string json)
        {
            try
            {
                return ChatContentParts.Serialize(ChatContentParts.Deserialize(json));
            }
            catch (System.Text.Json.JsonException)
            {
                return json;
            }
        }
    }

    private async Task EnsureMentionsAllowedAsync(
        ChatConversation conversation,
        ConversationAccess access,
        Guid senderUserId,
        IReadOnlyCollection<Guid> mentionIds,
        CancellationToken cancellationToken)
    {
        if (mentionIds.Count == 0)
        {
            return;
        }

        var eligible = await GetEligibleMentionUserIdsAsync(conversation, access.ClassContext, cancellationToken);
        if (mentionIds.Any(id => id == senderUserId || !eligible.Contains(id)))
        {
            throw new ConflictException(
                "One or more mentioned members are not available in this conversation.",
                "Chat.MentionRecipientUnavailable");
        }
    }

    private async Task<HashSet<Guid>> GetEligibleMentionUserIdsAsync(
        ChatConversation conversation,
        ChatClassContext classContext,
        CancellationToken cancellationToken)
    {
        if (conversation.Kind == ChatConversationKind.Direct.ToString())
        {
            var ids = new HashSet<Guid>();
            if (conversation.TeacherUserId is Guid teacherUserId)
            {
                ids.Add(teacherUserId);
            }

            if (conversation.StudentUserId is Guid studentUserId)
            {
                ids.Add(studentUserId);
            }

            return ids;
        }

        var students = await communicationRepository.GetActiveStudentsAsync(conversation.ClassId, cancellationToken);
        var eligible = students.Select(student => student.UserId).ToHashSet();
        eligible.Add(classContext.TeacherUserId);
        return eligible;
    }

    private async Task<ChatMessage> RequireReplySourceAsync(
        ChatConversation conversation,
        ConversationAccess access,
        Guid senderUserId,
        Guid replyToMessageId,
        CancellationToken cancellationToken)
    {
        var source = await communicationRepository.GetMessageForUpdateAsync(
            conversation.ConversationId,
            replyToMessageId,
            cancellationToken)
            ?? throw new ConflictException("The quoted message is not available.", "Chat.ReplySourceUnavailable");

        var hiddenIds = await communicationRepository.ListHiddenMessageIdsAsync(
            conversation.ConversationId,
            senderUserId,
            cancellationToken);
        if (source.RetractedAt is not null
            || hiddenIds.Contains(source.MessageId)
            || source.Kind != ChatMessageKind.User.ToString()
            || !ChatMembershipRules.IsSequenceVisible(access.Periods, source.Sequence))
        {
            throw new ConflictException("The quoted message is not available.", "Chat.ReplySourceUnavailable");
        }

        return source;
    }

    private static IReadOnlyList<Guid> CollectDirectoryIds(IEnumerable<ChatMessage> messages)
    {
        var ids = new HashSet<Guid>();
        foreach (var message in messages)
        {
            ids.Add(message.SenderUserId);
            if (message.ReplyToMessage is not null)
            {
                ids.Add(message.ReplyToMessage.SenderUserId);
            }

            foreach (var part in ChatContentParts.Deserialize(message.ContentParts))
            {
                if (part.UserId is Guid mentioned)
                {
                    ids.Add(mentioned);
                }
            }
        }

        return ids.ToList();
    }

    private async Task<IReadOnlySet<Guid>> ListPinnedMessageIdsAsync(
        Guid conversationId,
        CancellationToken cancellationToken)
    {
        var pins = await communicationRepository.ListActivePinsAsync(conversationId, cancellationToken) ?? [];
        return pins.Select(pin => pin.MessageId).ToHashSet();
    }

    private static ChatMessageDto MapMessage(
        ChatMessage message,
        IReadOnlyDictionary<Guid, (string FullName, string RoleName)> directory,
        Guid viewerUserId,
        bool canSend,
        IReadOnlySet<Guid> hiddenIds,
        IReadOnlyList<ChatMembershipPeriod> periods,
        IReadOnlySet<Guid> pinnedIds)
    {
        var name = message.Sender?.FullName;
        var role = message.Sender?.Role?.RoleName;
        if (directory.TryGetValue(message.SenderUserId, out var info))
        {
            name ??= info.FullName;
            role ??= info.RoleName;
        }

        var senderRole = string.Equals(role, RoleNames.Teacher, StringComparison.Ordinal)
            ? RoleNames.Teacher
            : RoleNames.Student;
        var isUser = string.Equals(message.Kind, ChatMessageKind.User.ToString(), StringComparison.Ordinal);
        var isRetracted = message.RetractedAt is not null;
        var isSender = message.SenderUserId == viewerUserId;
        var isPinned = pinnedIds.Contains(message.MessageId);
        var capabilities = new ChatMessageCapabilitiesDto(
            CanReply: canSend && isUser && !isRetracted,
            CanReact: canSend && isUser && !isRetracted,
            CanRecall: canSend && isUser && isSender && !isRetracted,
            CanDeleteForMe: isUser,
            CanPin: canSend && isUser && !isRetracted,
            CanUnpin: canSend && isPinned && !isRetracted);

        if (isRetracted)
        {
            return new ChatMessageDto(
                message.MessageId,
                message.ConversationId,
                message.Sequence,
                message.SenderUserId,
                name ?? string.Empty,
                senderRole,
                message.ClientMessageId,
                null,
                message.Kind,
                message.SentAt,
                [],
                [],
                true,
                null,
                [],
                capabilities,
                false);
        }

        var parts = ChatContentParts.Deserialize(message.ContentParts);
        if (parts.Count == 0 && !string.IsNullOrWhiteSpace(message.Text))
        {
            parts = [new ChatContentPartDto(ChatContentParts.TextType, message.Text, null)];
        }

        var reactions = message.Reactions
            .GroupBy(reaction => reaction.EmojiCode)
            .Select(group => new ChatReactionSummaryDto(
                group.Key,
                group.Count(),
                group.Any(item => item.UserId == viewerUserId)))
            .OrderBy(item => ChatReactionCodes.Allowlist.ToList().IndexOf(item.EmojiCode) is int index && index >= 0 ? index : 99)
            .ThenBy(item => item.EmojiCode)
            .ToList();

        return new ChatMessageDto(
            message.MessageId,
            message.ConversationId,
            message.Sequence,
            message.SenderUserId,
            name ?? string.Empty,
            senderRole,
            message.ClientMessageId,
            message.Text,
            message.Kind,
            message.SentAt,
            message.Attachments
                .OrderBy(item => item.OriginalFileName)
                .ThenBy(item => item.AttachmentId)
                .Select(MapAttachment)
                .ToList(),
            parts,
            false,
            BuildReplyPreview(message, directory, hiddenIds, periods),
            reactions,
            capabilities,
            isPinned);
    }

    private static ChatReplyPreviewDto? BuildReplyPreview(
        ChatMessage message,
        IReadOnlyDictionary<Guid, (string FullName, string RoleName)> directory,
        IReadOnlySet<Guid> hiddenIds,
        IReadOnlyList<ChatMembershipPeriod> periods)
    {
        if (message.ReplyToMessageId is null)
        {
            return null;
        }

        var source = message.ReplyToMessage;
        if (source is null || !ChatMembershipRules.IsSequenceVisible(periods, source.Sequence))
        {
            return new ChatReplyPreviewDto(ChatReplyPreviewStatuses.Unavailable);
        }

        if (hiddenIds.Contains(source.MessageId))
        {
            return new ChatReplyPreviewDto(ChatReplyPreviewStatuses.HiddenForMe, source.MessageId);
        }

        if (source.RetractedAt is not null)
        {
            return new ChatReplyPreviewDto(ChatReplyPreviewStatuses.Retracted, source.MessageId);
        }

        var senderName = source.Sender?.FullName;
        if (directory.TryGetValue(source.SenderUserId, out var info))
        {
            senderName ??= info.FullName;
        }

        return new ChatReplyPreviewDto(
            ChatReplyPreviewStatuses.Available,
            source.MessageId,
            senderName,
            TruncateSnippet(source.Text),
            MediaLabel(source.Attachments));
    }

    private static string? TruncateSnippet(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var trimmed = text.Trim();
        return trimmed.Length <= 80 ? trimmed : $"{trimmed[..80]}…";
    }

    private static string? MediaLabel(IEnumerable<ChatAttachment> attachments)
    {
        var list = attachments.ToList();
        if (list.Count == 0)
        {
            return null;
        }

        if (list.Any(item => item.MediaKind == ChatMediaKind.Audio))
        {
            return "Ghi âm";
        }

        if (list.Any(item => item.MediaKind == ChatMediaKind.Image))
        {
            return "Ảnh";
        }

        return "File";
    }

    private static string? PreviewText(ChatMessage? message)
    {
        if (message is null)
        {
            return null;
        }

        if (message.RetractedAt is not null)
        {
            return "Tin nhắn đã thu hồi";
        }

        if (!string.IsNullOrWhiteSpace(message.Text))
        {
            return message.Text;
        }

        return MediaLabel(message.Attachments) ?? message.Attachments
            .OrderBy(item => item.OriginalFileName)
            .Select(item => item.OriginalFileName)
            .FirstOrDefault();
    }

    private static ChatAttachmentDto MapAttachment(ChatAttachment attachment)
        => new(
            attachment.AttachmentId,
            attachment.ConversationId,
            attachment.MessageId,
            attachment.OriginalFileName,
            attachment.MediaKind,
            attachment.ContentType,
            attachment.SizeBytes,
            attachment.Width,
            attachment.Height,
            attachment.Status,
            attachment.DurationMs);

    private sealed record ConversationAccess(
        ChatConversation Conversation,
        ChatClassContext ClassContext,
        IReadOnlyList<ChatMembershipPeriod> Periods,
        IReadOnlyList<ChatMembershipPeriod> AllPeriods);
}
