using Microsoft.EntityFrameworkCore;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.Communication.Models;
using TuteClass.Domain.Entities.Communication;
using TuteClass.Domain.Enums;
using TuteClass.Infrastructure.Persistence;

namespace TuteClass.Infrastructure.Repositories;

/// <summary>
/// EF implementation for ICommunicationRepository.
/// </summary>
public sealed class CommunicationRepository(ApplicationDbContext context) : ICommunicationRepository
{
    public async Task<ChatClassContext?> GetClassContextAsync(
        Guid classId,
        CancellationToken cancellationToken = default)
    {
        return await context.Classes
            .AsNoTracking()
            .Where(c => c.ClassId == classId)
            .Select(c => new ChatClassContext(
                c.ClassId,
                c.ClassName,
                c.Subject.SubjectName,
                c.Status,
                c.TeacherId,
                c.Teacher.UserId,
                c.Teacher.User.FullName,
                c.Teacher.User.AvatarUrl))
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<ChatEnrollmentContext?> GetEnrollmentContextAsync(
        Guid classId,
        Guid studentProfileId,
        CancellationToken cancellationToken = default)
    {
        return await context.ClassStudents
            .AsNoTracking()
            .Where(cs => cs.ClassId == classId && cs.StudentId == studentProfileId)
            .Select(cs => new ChatEnrollmentContext(
                cs.ClassStudentId,
                cs.StudentId,
                cs.Student.UserId,
                cs.Status))
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<ChatActiveStudentContext>> GetActiveStudentsAsync(
        Guid classId,
        CancellationToken cancellationToken = default)
    {
        var active = ClassStudentStatus.Active.ToString();
        return await context.ClassStudents
            .AsNoTracking()
            .Where(cs => cs.ClassId == classId && cs.Status == active)
            .OrderBy(cs => cs.Student.User.FullName)
            .Select(cs => new ChatActiveStudentContext(
                cs.StudentId,
                cs.Student.UserId,
                cs.ClassStudentId,
                cs.Student.User.FullName,
                cs.Student.User.AvatarUrl))
            .ToListAsync(cancellationToken);
    }

    public async Task<ChatConversation?> GetClassConversationAsync(
        Guid classId,
        CancellationToken cancellationToken = default)
    {
        var kind = ChatConversationKind.Class.ToString();
        var local = context.ChatConversations.Local
            .FirstOrDefault(c => c.ClassId == classId && c.Kind == kind && !c.IsDeleted);
        if (local is not null)
        {
            return local;
        }

        return await context.ChatConversations
            .FirstOrDefaultAsync(
                c => c.ClassId == classId && c.Kind == kind,
                cancellationToken);
    }

    public async Task<ChatConversation?> GetDirectConversationAsync(
        Guid classId,
        Guid teacherUserId,
        Guid studentUserId,
        CancellationToken cancellationToken = default)
    {
        var kind = ChatConversationKind.Direct.ToString();
        var local = context.ChatConversations.Local
            .FirstOrDefault(c =>
                c.ClassId == classId
                && c.Kind == kind
                && c.TeacherUserId == teacherUserId
                && c.StudentUserId == studentUserId
                && !c.IsDeleted);
        if (local is not null)
        {
            return local;
        }

        return await context.ChatConversations
            .FirstOrDefaultAsync(
                c => c.ClassId == classId
                     && c.Kind == kind
                     && c.TeacherUserId == teacherUserId
                     && c.StudentUserId == studentUserId,
                cancellationToken);
    }

    public Task<ChatConversation?> GetConversationByIdAsync(
        Guid conversationId,
        CancellationToken cancellationToken = default)
    {
        return context.ChatConversations
            .FirstOrDefaultAsync(c => c.ConversationId == conversationId, cancellationToken);
    }

    public async Task<ChatConversation?> GetConversationForUpdateAsync(
        Guid conversationId,
        CancellationToken cancellationToken = default)
    {
        if (context.Database.IsNpgsql())
        {
            await context.Database
                .SqlQuery<Guid>($"""
                    SELECT "ConversationId" AS "Value"
                    FROM "ChatConversations"
                    WHERE "ConversationId" = {conversationId} AND "IsDeleted" = false
                    FOR UPDATE
                    """)
                .ToListAsync(cancellationToken);
        }

        return await context.ChatConversations
            .FirstOrDefaultAsync(c => c.ConversationId == conversationId, cancellationToken);
    }

    public async Task<IReadOnlyList<ChatConversation>> GetConversationsForClassAsync(
        Guid classId,
        CancellationToken cancellationToken = default)
    {
        return await context.ChatConversations
            .Where(c => c.ClassId == classId)
            .OrderBy(c => c.Kind)
            .ThenBy(c => c.ConversationId)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<ChatConversation>> ListClassKindConversationsAsync(
        int limit,
        CancellationToken cancellationToken = default)
    {
        var kind = ChatConversationKind.Class.ToString();
        var take = Math.Clamp(limit, 1, 200);
        return await context.ChatConversations
            .Where(c => c.Kind == kind)
            .OrderBy(c => c.ConversationId)
            .Take(take)
            .ToListAsync(cancellationToken);
    }

    public async Task AddConversationAsync(
        ChatConversation conversation,
        CancellationToken cancellationToken = default)
    {
        await context.ChatConversations.AddAsync(conversation, cancellationToken);
    }

    public async Task<IReadOnlyList<ChatMembershipPeriod>> GetPeriodsAsync(
        Guid conversationId,
        CancellationToken cancellationToken = default)
    {
        return await context.ChatMembershipPeriods
            .Where(p => p.ConversationId == conversationId)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<ChatMembershipPeriod>> GetPeriodsForUserAsync(
        Guid conversationId,
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var persisted = await context.ChatMembershipPeriods
            .Where(p => p.ConversationId == conversationId && p.UserId == userId)
            .ToListAsync(cancellationToken);

        var local = context.ChatMembershipPeriods.Local
            .Where(p => p.ConversationId == conversationId && p.UserId == userId && !p.IsDeleted)
            .ToList();

        return persisted
            .Concat(local.Where(period => persisted.All(existing => existing.MembershipPeriodId != period.MembershipPeriodId)))
            .ToList();
    }

    public async Task AddPeriodAsync(
        ChatMembershipPeriod period,
        CancellationToken cancellationToken = default)
    {
        await context.ChatMembershipPeriods.AddAsync(period, cancellationToken);
    }

    public Task<ChatMessage?> GetMessageByClientIdAsync(
        Guid conversationId,
        Guid senderUserId,
        Guid clientMessageId,
        CancellationToken cancellationToken = default)
    {
        return context.ChatMessages
            .Include(m => m.Sender)
                .ThenInclude(u => u.Role)
            .Include(m => m.Attachments)
            .Include(m => m.Reactions)
            .Include(m => m.ReplyToMessage)
                .ThenInclude(reply => reply!.Attachments)
            .Include(m => m.ReplyToMessage)
                .ThenInclude(reply => reply!.Sender)
            .FirstOrDefaultAsync(
                m => m.ConversationId == conversationId
                     && m.SenderUserId == senderUserId
                     && m.ClientMessageId == clientMessageId,
                cancellationToken);
    }

    public async Task AddMessageAsync(ChatMessage message, CancellationToken cancellationToken = default)
    {
        await context.ChatMessages.AddAsync(message, cancellationToken);
    }

    public Task<ChatMessage?> GetMessageByIdAsync(
        Guid conversationId,
        Guid messageId,
        CancellationToken cancellationToken = default)
    {
        return MessageGraph()
            .FirstOrDefaultAsync(
                m => m.ConversationId == conversationId && m.MessageId == messageId,
                cancellationToken);
    }

    public async Task<ChatMessage?> GetMessageForUpdateAsync(
        Guid conversationId,
        Guid messageId,
        CancellationToken cancellationToken = default)
    {
        if (context.Database.IsNpgsql())
        {
            await context.Database
                .SqlQuery<Guid>($"""
                    SELECT "MessageId" AS "Value"
                    FROM "ChatMessages"
                    WHERE "ConversationId" = {conversationId}
                      AND "MessageId" = {messageId}
                      AND "IsDeleted" = false
                    FOR UPDATE
                    """)
                .ToListAsync(cancellationToken);
        }

        return await GetMessageByIdAsync(conversationId, messageId, cancellationToken);
    }

    public async Task<IReadOnlyList<ChatMessage>> ListMessagesAroundAsync(
        Guid conversationId,
        long sequence,
        int beforeCount,
        int afterCount,
        CancellationToken cancellationToken = default)
    {
        var before = await MessageGraph()
            .Where(m => m.ConversationId == conversationId && m.Sequence < sequence)
            .OrderByDescending(m => m.Sequence)
            .Take(beforeCount)
            .ToListAsync(cancellationToken);
        before.Reverse();

        var targetAndAfter = await MessageGraph()
            .Where(m => m.ConversationId == conversationId && m.Sequence >= sequence)
            .OrderBy(m => m.Sequence)
            .Take(afterCount + 1)
            .ToListAsync(cancellationToken);

        return before.Concat(targetAndAfter).ToList();
    }

    public async Task<IReadOnlySet<Guid>> ListHiddenMessageIdsAsync(
        Guid conversationId,
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var ids = await context.ChatMessageUserStates
            .Where(state => state.UserId == userId && state.Message.ConversationId == conversationId)
            .Select(state => state.MessageId)
            .ToListAsync(cancellationToken);
        return ids.ToHashSet();
    }

    public Task<ChatMessageUserState?> GetUserStateAsync(
        Guid messageId,
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        return context.ChatMessageUserStates
            .FirstOrDefaultAsync(state => state.MessageId == messageId && state.UserId == userId, cancellationToken);
    }

    public async Task AddUserStateAsync(ChatMessageUserState state, CancellationToken cancellationToken = default)
    {
        await context.ChatMessageUserStates.AddAsync(state, cancellationToken);
    }

    public Task<ChatReaction?> GetReactionAsync(
        Guid messageId,
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        return context.ChatReactions
            .FirstOrDefaultAsync(reaction => reaction.MessageId == messageId && reaction.UserId == userId, cancellationToken);
    }

    public async Task AddReactionAsync(ChatReaction reaction, CancellationToken cancellationToken = default)
    {
        await context.ChatReactions.AddAsync(reaction, cancellationToken);
    }

    public Task RemoveReactionAsync(ChatReaction reaction, CancellationToken cancellationToken = default)
    {
        context.ChatReactions.Remove(reaction);
        return Task.CompletedTask;
    }

    public async Task AddMentionAsync(ChatMessageMention mention, CancellationToken cancellationToken = default)
    {
        await context.ChatMessageMentions.AddAsync(mention, cancellationToken);
    }

    private IQueryable<ChatMessage> MessageGraph()
        => context.ChatMessages
            .Include(m => m.Sender)
                .ThenInclude(u => u.Role)
            .Include(m => m.Attachments)
            .Include(m => m.Reactions)
            .Include(m => m.ReplyToMessage)
                .ThenInclude(reply => reply!.Attachments)
            .Include(m => m.ReplyToMessage)
                .ThenInclude(reply => reply!.Sender);

    public async Task<IReadOnlyList<ChatMessage>> ListMessagesAsync(
        Guid conversationId,
        long? beforeSequence,
        long? afterSequence,
        int limit,
        CancellationToken cancellationToken = default)
    {
        var query = MessageGraph()
            .Where(m => m.ConversationId == conversationId);

        if (beforeSequence.HasValue)
        {
            query = query.Where(m => m.Sequence < beforeSequence.Value);
        }
        else if (afterSequence.HasValue)
        {
            query = query.Where(m => m.Sequence > afterSequence.Value);
        }

        if (afterSequence.HasValue)
        {
            return await query
                .OrderBy(m => m.Sequence)
                .Take(limit)
                .ToListAsync(cancellationToken);
        }

        var page = await query
            .OrderByDescending(m => m.Sequence)
            .Take(limit)
            .ToListAsync(cancellationToken);
        page.Reverse();
        return page;
    }

    public Task<ChatMessage?> GetLastUserMessageAsync(
        Guid conversationId,
        CancellationToken cancellationToken = default)
    {
        var kind = ChatMessageKind.User.ToString();
        return context.ChatMessages
            .Include(m => m.Attachments)
            .Where(m => m.ConversationId == conversationId && m.Kind == kind)
            .OrderByDescending(m => m.Sequence)
            .FirstOrDefaultAsync(cancellationToken);
    }

    public Task<ChatMessage?> GetLastVisibleUserMessageAsync(
        Guid conversationId,
        Guid readerUserId,
        CancellationToken cancellationToken = default)
    {
        var kind = ChatMessageKind.User.ToString();
        return context.ChatMessages
            .Include(m => m.Attachments)
            .Where(m =>
                m.ConversationId == conversationId
                && m.Kind == kind
                && !context.ChatMessageUserStates.Any(state =>
                    state.MessageId == m.MessageId && state.UserId == readerUserId))
            .OrderByDescending(m => m.Sequence)
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<long>> ListUnreadSequencesAsync(
        Guid conversationId,
        Guid readerUserId,
        long lastReadSequence,
        CancellationToken cancellationToken = default)
    {
        var kind = ChatMessageKind.User.ToString();
        return await context.ChatMessages
            .Where(m =>
                m.ConversationId == conversationId
                && m.Kind == kind
                && m.SenderUserId != readerUserId
                && m.Sequence > lastReadSequence
                && m.RetractedAt == null
                && !context.ChatMessageUserStates.Any(state =>
                    state.MessageId == m.MessageId && state.UserId == readerUserId))
            .Select(m => m.Sequence)
            .ToListAsync(cancellationToken);
    }

    public Task<ChatReadState?> GetReadStateAsync(
        Guid conversationId,
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        return context.ChatReadStates
            .FirstOrDefaultAsync(
                s => s.ConversationId == conversationId && s.UserId == userId,
                cancellationToken);
    }

    public async Task AddReadStateAsync(ChatReadState state, CancellationToken cancellationToken = default)
    {
        await context.ChatReadStates.AddAsync(state, cancellationToken);
    }

    public async Task AddOutboxAsync(ChatOutbox item, CancellationToken cancellationToken = default)
    {
        await context.ChatOutbox.AddAsync(item, cancellationToken);
    }

    public async Task<IReadOnlyList<ChatOutbox>> ClaimDueOutboxAsync(
        Guid claimId,
        DateTime utcNow,
        DateTime leaseExpiresAt,
        int batchSize,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(batchSize);

        if (context.Database.IsNpgsql())
        {
            await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
            var ids = await context.Database
                .SqlQuery<Guid>($"""
                    WITH cte AS (
                        SELECT "ChatOutboxId"
                        FROM "ChatOutbox"
                        WHERE ("Status" = {ChatOutboxStatus.Pending}
                               AND ("NextAttemptAt" IS NULL OR "NextAttemptAt" <= {utcNow}))
                           OR ("Status" = {ChatOutboxStatus.Processing}
                               AND "LeaseExpiresAt" IS NOT NULL
                               AND "LeaseExpiresAt" <= {utcNow})
                        ORDER BY "OccurredAt", "ChatOutboxId"
                        FOR UPDATE SKIP LOCKED
                        LIMIT {batchSize}
                    )
                    UPDATE "ChatOutbox" AS o
                    SET "Status" = {ChatOutboxStatus.Processing},
                        "ClaimId" = {claimId},
                        "LeaseExpiresAt" = {leaseExpiresAt},
                        "UpdatedAt" = {utcNow}
                    FROM cte
                    WHERE o."ChatOutboxId" = cte."ChatOutboxId"
                    RETURNING o."ChatOutboxId" AS "Value"
                    """)
                .ToListAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            if (ids.Count == 0)
            {
                return [];
            }

            return await context.ChatOutbox
                .Where(e => ids.Contains(e.ChatOutboxId) && e.ClaimId == claimId)
                .ToListAsync(cancellationToken);
        }

        var candidates = await context.ChatOutbox
            .Where(e =>
                (e.Status == ChatOutboxStatus.Pending
                 && (e.NextAttemptAt == null || e.NextAttemptAt <= utcNow))
                || (e.Status == ChatOutboxStatus.Processing
                    && e.LeaseExpiresAt != null
                    && e.LeaseExpiresAt <= utcNow))
            .OrderBy(e => e.OccurredAt)
            .ThenBy(e => e.ChatOutboxId)
            .Take(batchSize)
            .ToListAsync(cancellationToken);

        foreach (var candidate in candidates)
        {
            candidate.Status = ChatOutboxStatus.Processing;
            candidate.ClaimId = claimId;
            candidate.LeaseExpiresAt = leaseExpiresAt;
            candidate.UpdatedAt = utcNow;
        }

        if (candidates.Count > 0)
        {
            await context.SaveChangesAsync(cancellationToken);
        }

        return candidates;
    }

    public Task<ChatOutbox?> GetOwnedOutboxAsync(
        Guid chatOutboxId,
        Guid claimId,
        CancellationToken cancellationToken = default)
    {
        return context.ChatOutbox.FirstOrDefaultAsync(
            e => e.ChatOutboxId == chatOutboxId
                 && e.ClaimId == claimId
                 && e.Status == ChatOutboxStatus.Processing,
            cancellationToken);
    }

    public async Task<IReadOnlyDictionary<Guid, (string FullName, string RoleName)>> GetUserDirectoryAsync(
        IReadOnlyCollection<Guid> userIds,
        CancellationToken cancellationToken = default)
    {
        if (userIds.Count == 0)
        {
            return new Dictionary<Guid, (string FullName, string RoleName)>();
        }

        var rows = await context.Users
            .AsNoTracking()
            .Where(u => userIds.Contains(u.UserId))
            .Select(u => new { u.UserId, u.FullName, RoleName = u.Role.RoleName })
            .ToListAsync(cancellationToken);

        return rows.ToDictionary(row => row.UserId, row => (row.FullName, row.RoleName));
    }

    public async Task AddAttachmentAsync(ChatAttachment attachment, CancellationToken cancellationToken = default)
    {
        await context.ChatAttachments.AddAsync(attachment, cancellationToken);
    }

    public Task<ChatAttachment?> GetAttachmentByIdAsync(
        Guid attachmentId,
        CancellationToken cancellationToken = default)
    {
        return context.ChatAttachments
            .Include(a => a.Message)
            .FirstOrDefaultAsync(a => a.AttachmentId == attachmentId, cancellationToken);
    }

    public async Task<IReadOnlyList<ChatAttachment>> GetAttachmentsByIdsForUpdateAsync(
        IReadOnlyCollection<Guid> attachmentIds,
        CancellationToken cancellationToken = default)
    {
        if (attachmentIds.Count == 0)
        {
            return [];
        }

        var ids = attachmentIds.Distinct().ToArray();
        if (context.Database.IsNpgsql())
        {
            await context.Database
                .SqlQuery<Guid>($"""
                    SELECT "AttachmentId" AS "Value"
                    FROM "ChatAttachments"
                    WHERE "AttachmentId" = ANY({ids}) AND "IsDeleted" = false
                    FOR UPDATE
                    """)
                .ToListAsync(cancellationToken);
        }

        return await context.ChatAttachments
            .Where(a => ids.Contains(a.AttachmentId))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<ChatAttachment>> ListUnattachedByUploaderAsync(
        Guid conversationId,
        Guid uploadedByUserId,
        CancellationToken cancellationToken = default)
    {
        return await context.ChatAttachments
            .Where(a =>
                a.ConversationId == conversationId
                && a.UploadedByUserId == uploadedByUserId
                && a.MessageId == null
                && (a.Status == ChatAttachmentStatus.Pending
                    || a.Status == ChatAttachmentStatus.Scanning
                    || a.Status == ChatAttachmentStatus.Ready))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<ChatAttachment>> ListAttachedAsync(
        Guid conversationId,
        IReadOnlyCollection<string> mediaKinds,
        long? beforeSequence,
        int limit,
        Guid readerUserId,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(limit);
        var kinds = mediaKinds.Distinct(StringComparer.Ordinal).ToArray();
        var query = context.ChatAttachments
            .Include(a => a.Message)
            .Where(a =>
                a.ConversationId == conversationId
                && a.Status == ChatAttachmentStatus.Attached
                && a.MessageId != null
                && a.Message != null
                && a.Message.RetractedAt == null
                && kinds.Contains(a.MediaKind)
                && !context.ChatMessageUserStates.Any(state =>
                    state.MessageId == a.MessageId && state.UserId == readerUserId));

        if (beforeSequence.HasValue)
        {
            query = query.Where(a => a.Message!.Sequence < beforeSequence.Value);
        }

        return await query
            .OrderByDescending(a => a.Message!.Sequence)
            .ThenByDescending(a => a.AttachmentId)
            .Take(limit)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<ChatAttachment>> ListExpiredUnattachedAsync(
        DateTime utcNow,
        int limit,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(limit);
        return await context.ChatAttachments
            .Where(a =>
                a.MessageId == null
                && a.ExpiresAt != null
                && a.ExpiresAt <= utcNow
                && (a.Status == ChatAttachmentStatus.Pending || a.Status == ChatAttachmentStatus.Ready))
            .OrderBy(a => a.ExpiresAt)
            .ThenBy(a => a.AttachmentId)
            .Take(limit)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<ChatMessagePin>> ListActivePinsAsync(
        Guid conversationId,
        CancellationToken cancellationToken = default)
    {
        return await PinGraph()
            .Where(pin => pin.ConversationId == conversationId)
            .OrderByDescending(pin => pin.PinnedAt)
            .ThenByDescending(pin => pin.MessagePinId)
            .ToListAsync(cancellationToken);
    }

    public Task<ChatMessagePin?> GetActivePinByMessageAsync(
        Guid conversationId,
        Guid messageId,
        CancellationToken cancellationToken = default)
    {
        return PinGraph()
            .FirstOrDefaultAsync(
                pin => pin.ConversationId == conversationId && pin.MessageId == messageId,
                cancellationToken);
    }

    public Task<ChatMessagePin?> GetPinByIdAsync(
        Guid conversationId,
        Guid pinId,
        CancellationToken cancellationToken = default)
    {
        return PinGraph()
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(
                pin => pin.ConversationId == conversationId && pin.MessagePinId == pinId,
                cancellationToken);
    }

    public async Task AddPinAsync(ChatMessagePin pin, CancellationToken cancellationToken = default)
    {
        await context.ChatMessagePins.AddAsync(pin, cancellationToken);
    }

    public async Task AddMessageLinkAsync(ChatMessageLink link, CancellationToken cancellationToken = default)
    {
        await context.ChatMessageLinks.AddAsync(link, cancellationToken);
    }

    public async Task<IReadOnlyList<ChatMessageLink>> ListMessageLinksAsync(
        Guid conversationId,
        long? beforeSequence,
        int limit,
        Guid readerUserId,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(limit);
        var query = context.ChatMessageLinks
            .Include(link => link.Message)
            .Where(link =>
                link.ConversationId == conversationId
                && link.Message != null
                && link.Message.RetractedAt == null
                && !context.ChatMessageUserStates.Any(state =>
                    state.MessageId == link.MessageId && state.UserId == readerUserId));

        if (beforeSequence.HasValue)
        {
            query = query.Where(link => link.Message!.Sequence < beforeSequence.Value);
        }

        return await query
            .OrderByDescending(link => link.Message!.Sequence)
            .ThenByDescending(link => link.MessageLinkId)
            .Take(limit)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<ChatMessage>> ListMessagesMissingLinksAsync(
        Guid conversationId,
        int limit,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(limit);
        return await context.ChatMessages
            .Where(message =>
                message.ConversationId == conversationId
                && message.RetractedAt == null
                && message.Text != null
                && (message.Text.Contains("http://") || message.Text.Contains("https://"))
                && !context.ChatMessageLinks.Any(link => link.MessageId == message.MessageId))
            .OrderByDescending(message => message.Sequence)
            .Take(limit)
            .ToListAsync(cancellationToken);
    }

    public Task<ChatUserPreferences?> GetUserPreferencesAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        return context.ChatUserPreferences
            .FirstOrDefaultAsync(item => item.UserId == userId, cancellationToken);
    }

    public async Task AddUserPreferencesAsync(
        ChatUserPreferences preferences,
        CancellationToken cancellationToken = default)
    {
        await context.ChatUserPreferences.AddAsync(preferences, cancellationToken);
    }

    public async Task<IReadOnlyList<ChatUnreadClassDto>> GetUnreadSummaryAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var kind = ChatMessageKind.User.ToString();
        var rows = await (
            from message in context.ChatMessages
            join conversation in context.ChatConversations
                on message.ConversationId equals conversation.ConversationId
            join cls in context.Classes
                on conversation.ClassId equals cls.ClassId
            join period in context.ChatMembershipPeriods
                on conversation.ConversationId equals period.ConversationId
            join read in context.ChatReadStates
                on new { conversation.ConversationId, UserId = userId }
                equals new { read.ConversationId, read.UserId }
                into reads
            from read in reads.DefaultIfEmpty()
            where period.UserId == userId
                && period.HistoryRevokedAt == null
                && message.Kind == kind
                && message.SenderUserId != userId
                && message.RetractedAt == null
                && message.Sequence > (read == null ? 0 : read.LastReadSequence)
                && message.Sequence >= period.StartSequence
                && (period.EndSequence == null || message.Sequence < period.EndSequence)
                && !context.ChatMessageUserStates.Any(state =>
                    state.MessageId == message.MessageId && state.UserId == userId)
            select new { conversation.ClassId, cls.ClassName, message.MessageId }
        ).ToListAsync(cancellationToken);

        return rows
            .GroupBy(item => new { item.ClassId, item.ClassName })
            .Select(group => new ChatUnreadClassDto(
                group.Key.ClassId,
                group.Key.ClassName,
                group.Select(item => item.MessageId).Distinct().Count()))
            .Where(item => item.UnreadCount > 0)
            .OrderBy(item => item.ClassName)
            .ToList();
    }

    private IQueryable<ChatMessagePin> PinGraph()
        => context.ChatMessagePins
            .Include(pin => pin.Message)
                .ThenInclude(message => message.Attachments)
            .Include(pin => pin.Message)
                .ThenInclude(message => message.Sender);
}
