using FluentAssertions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.Communication;
using TuteClass.Application.Services.Communication.Models;
using TuteClass.Application.Services.Communication.Validators;
using TuteClass.Application.UnitTests.TestHelpers;
using TuteClass.Domain.Entities.Communication;
using TuteClass.Domain.Entities.Users;
using TuteClass.Domain.Enums;
using TuteClass.Infrastructure.FileStorage;

namespace TuteClass.Application.UnitTests.Services.Communication;

public sealed class CommunicationInteractionTests
{
    private readonly Mock<ICommunicationRepository> _repo = new();
    private readonly Mock<IUserRepository> _users = new();
    private readonly Mock<IUnitOfWork> _unitOfWork = new();
    private readonly Mock<IDateTime> _dateTime = new();
    private readonly Mock<INotificationOutboxWriter> _notifications = new();
    private readonly DateTime _now = new(2026, 9, 16, 4, 0, 0, DateTimeKind.Utc);

    public CommunicationInteractionTests()
    {
        _dateTime.Setup(x => x.UtcNow).Returns(_now);
        var transaction = new Mock<IApplicationTransaction>();
        transaction.Setup(x => x.CommitAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        transaction.Setup(x => x.RollbackAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        transaction.Setup(x => x.DisposeAsync()).Returns(ValueTask.CompletedTask);
        _unitOfWork.Setup(x => x.BeginTransactionAsync(It.IsAny<CancellationToken>())).ReturnsAsync(transaction.Object);
        _unitOfWork.Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);
        _repo.Setup(x => x.ListHiddenMessageIdsAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HashSet<Guid>());
        _repo.Setup(x => x.AddMentionAsync(It.IsAny<ChatMessageMention>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        _notifications.Setup(x => x.EnqueueAsync(It.IsAny<NotificationOutboxEnqueueCommand>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
    }

    [Fact]
    public async Task SendMessage_MentionOutsideClass_ThrowsUnavailable()
    {
        var teacherUserId = Guid.NewGuid();
        var outsider = Guid.NewGuid();
        var classId = Guid.NewGuid();
        var conversationId = Guid.NewGuid();
        var teacher = CreateTeacherUser(teacherUserId);
        var conversation = ClassConversation(conversationId, classId);

        SetupClass(classId, teacher);
        _repo.Setup(x => x.GetConversationForUpdateAsync(conversationId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(conversation);
        _repo.Setup(x => x.GetMessageByClientIdAsync(
                conversationId, teacherUserId, It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((ChatMessage?)null);
        _repo.Setup(x => x.GetPeriodsForUserAsync(conversationId, teacherUserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([OpenPeriod(conversationId, teacherUserId)]);
        _repo.Setup(x => x.GetPeriodsAsync(conversationId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([OpenPeriod(conversationId, teacherUserId)]);
        _repo.Setup(x => x.GetActiveStudentsAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        _repo.Setup(x => x.GetUserDirectoryAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, (string FullName, string RoleName)>
            {
                [outsider] = ("Người lạ", RoleNames.Student)
            });

        var act = () => CreateSut(teacher).SendMessageAsync(new SendChatMessageInput(
            conversationId,
            Guid.NewGuid(),
            string.Empty,
            null,
            [new ChatContentPartDto("mention", null, outsider)]));

        var ex = await act.Should().ThrowAsync<ConflictException>();
        ex.Which.Code.Should().Be("Chat.MentionRecipientUnavailable");
    }

    [Fact]
    public async Task SendMessage_NamedMention_EnqueuesChatInbox()
    {
        var teacherUserId = Guid.NewGuid();
        var studentUserId = Guid.NewGuid();
        var classId = Guid.NewGuid();
        var conversationId = Guid.NewGuid();
        var teacher = CreateTeacherUser(teacherUserId);
        var conversation = ClassConversation(conversationId, classId);

        SetupClass(classId, teacher);
        SetupSendable(conversation, teacherUserId);
        _repo.Setup(x => x.GetActiveStudentsAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([new ChatActiveStudentContext(Guid.NewGuid(), studentUserId, Guid.NewGuid(), "Minh")]);
        _repo.Setup(x => x.GetUserDirectoryAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, (string FullName, string RoleName)>
            {
                [studentUserId] = ("Minh", RoleNames.Student),
                [teacherUserId] = ("Cô Lan", RoleNames.Teacher)
            });

        await CreateSut(teacher).SendMessageAsync(new SendChatMessageInput(
            conversationId,
            Guid.NewGuid(),
            string.Empty,
            null,
            [new ChatContentPartDto("text", "Chào "), new ChatContentPartDto("mention", null, studentUserId)]));

        _repo.Verify(x => x.AddMentionAsync(
            It.Is<ChatMessageMention>(item => item.MentionedUserId == studentUserId),
            It.IsAny<CancellationToken>()), Times.Once);
        _notifications.Verify(x => x.EnqueueAsync(
            It.Is<NotificationOutboxEnqueueCommand>(command =>
                command.EventType == NotificationEventTypes.ChatMentioned
                && command.Category == NotificationCategory.Chat
                && command.ConversationId == conversationId
                && command.ClassId == classId
                && command.RecipientUserIds.Single() == studentUserId),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task SendMessage_MentionAllInClass_ExpandsEligibleMembers()
    {
        var teacherUserId = Guid.NewGuid();
        var studentA = Guid.NewGuid();
        var studentB = Guid.NewGuid();
        var classId = Guid.NewGuid();
        var conversationId = Guid.NewGuid();
        var teacher = CreateTeacherUser(teacherUserId);
        var conversation = ClassConversation(conversationId, classId);

        SetupClass(classId, teacher);
        SetupSendable(conversation, teacherUserId);
        _repo.Setup(x => x.GetActiveStudentsAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                new ChatActiveStudentContext(Guid.NewGuid(), studentA, Guid.NewGuid(), "An"),
                new ChatActiveStudentContext(Guid.NewGuid(), studentB, Guid.NewGuid(), "Bình")
            ]);
        _repo.Setup(x => x.GetUserDirectoryAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, (string FullName, string RoleName)>
            {
                [teacherUserId] = ("Cô Lan", RoleNames.Teacher)
            });

        await CreateSut(teacher).SendMessageAsync(new SendChatMessageInput(
            conversationId,
            Guid.NewGuid(),
            string.Empty,
            null,
            [new ChatContentPartDto("mentionAll"), new ChatContentPartDto("text", " họp nhé")]));

        _repo.Verify(x => x.AddMentionAsync(It.IsAny<ChatMessageMention>(), It.IsAny<CancellationToken>()), Times.Exactly(2));
        _repo.Verify(x => x.AddMentionAsync(
            It.Is<ChatMessageMention>(item => item.MentionedUserId == studentA),
            It.IsAny<CancellationToken>()), Times.Once);
        _repo.Verify(x => x.AddMentionAsync(
            It.Is<ChatMessageMention>(item => item.MentionedUserId == studentB),
            It.IsAny<CancellationToken>()), Times.Once);
        _notifications.Verify(x => x.EnqueueAsync(
            It.Is<NotificationOutboxEnqueueCommand>(command =>
                command.EventType == NotificationEventTypes.ChatMentioned
                && command.RecipientUserIds.Count == 2
                && command.RecipientUserIds.Contains(studentA)
                && command.RecipientUserIds.Contains(studentB)
                && !command.RecipientUserIds.Contains(teacherUserId)),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task SendMessage_MentionAllInDirect_ThrowsNotAllowed()
    {
        var teacherUserId = Guid.NewGuid();
        var studentUserId = Guid.NewGuid();
        var classId = Guid.NewGuid();
        var conversationId = Guid.NewGuid();
        var teacher = CreateTeacherUser(teacherUserId);
        var conversation = DirectConversation(conversationId, classId, teacherUserId, studentUserId);

        SetupClass(classId, teacher);
        SetupSendable(conversation, teacherUserId);
        _repo.Setup(x => x.GetActiveStudentsAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([new ChatActiveStudentContext(Guid.NewGuid(), studentUserId, Guid.NewGuid(), "Minh")]);

        var act = () => CreateSut(teacher).SendMessageAsync(new SendChatMessageInput(
            conversationId,
            Guid.NewGuid(),
            string.Empty,
            null,
            [new ChatContentPartDto("mentionAll")]));

        var ex = await act.Should().ThrowAsync<ConflictException>();
        ex.Which.Code.Should().Be("Chat.MentionAllNotAllowed");
        _notifications.Verify(
            x => x.EnqueueAsync(It.IsAny<NotificationOutboxEnqueueCommand>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task Recall_OtherUsersMessage_ThrowsForbidden()
    {
        var teacherUserId = Guid.NewGuid();
        var studentUserId = Guid.NewGuid();
        var classId = Guid.NewGuid();
        var conversationId = Guid.NewGuid();
        var messageId = Guid.NewGuid();
        var teacher = CreateTeacherUser(teacherUserId);
        var conversation = ClassConversation(conversationId, classId);
        var studentMessage = new ChatMessage
        {
            MessageId = messageId,
            ConversationId = conversationId,
            Sequence = 2,
            SenderUserId = studentUserId,
            Kind = ChatMessageKind.User.ToString(),
            SentAt = _now.AddHours(-5)
        };

        SetupClass(classId, teacher);
        _repo.Setup(x => x.GetConversationForUpdateAsync(conversationId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(conversation);
        _repo.Setup(x => x.GetPeriodsForUserAsync(conversationId, teacherUserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([OpenPeriod(conversationId, teacherUserId)]);
        _repo.Setup(x => x.GetPeriodsAsync(conversationId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([OpenPeriod(conversationId, teacherUserId)]);
        _repo.Setup(x => x.GetMessageForUpdateAsync(conversationId, messageId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(studentMessage);

        var act = () => CreateSut(teacher).RecallMessageAsync(new ChatMessageActionInput(conversationId, messageId));

        await act.Should().ThrowAsync<ForbiddenException>();
        studentMessage.RetractedAt.Should().BeNull();
    }

    [Fact]
    public async Task Recall_OwnMessageAfterLongTime_Succeeds()
    {
        var teacherUserId = Guid.NewGuid();
        var classId = Guid.NewGuid();
        var conversationId = Guid.NewGuid();
        var messageId = Guid.NewGuid();
        var teacher = CreateTeacherUser(teacherUserId);
        var conversation = ClassConversation(conversationId, classId);
        var own = new ChatMessage
        {
            MessageId = messageId,
            ConversationId = conversationId,
            Sequence = 4,
            SenderUserId = teacherUserId,
            Kind = ChatMessageKind.User.ToString(),
            SentAt = _now.AddDays(-3)
        };

        SetupClass(classId, teacher);
        _repo.Setup(x => x.GetConversationForUpdateAsync(conversationId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(conversation);
        _repo.Setup(x => x.GetPeriodsForUserAsync(conversationId, teacherUserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([OpenPeriod(conversationId, teacherUserId)]);
        _repo.Setup(x => x.GetPeriodsAsync(conversationId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([OpenPeriod(conversationId, teacherUserId)]);
        _repo.Setup(x => x.GetMessageForUpdateAsync(conversationId, messageId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(own);

        await CreateSut(teacher).RecallMessageAsync(new ChatMessageActionInput(conversationId, messageId));

        own.RetractedAt.Should().Be(_now);
        own.RetractedByUserId.Should().Be(teacherUserId);
        _repo.Verify(x => x.AddOutboxAsync(
            It.Is<ChatOutbox>(item =>
                item.EventType == ChatOutboxEventTypes.MessageRecalled
                && item.PayloadJson.Contains(messageId.ToString(), StringComparison.OrdinalIgnoreCase)),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task OpenContent_HiddenForMe_ThrowsNotFound()
    {
        var teacherUserId = Guid.NewGuid();
        var classId = Guid.NewGuid();
        var conversationId = Guid.NewGuid();
        var teacher = CreateTeacherUser(teacherUserId);
        var messageId = Guid.NewGuid();
        var attachment = new ChatAttachment
        {
            AttachmentId = Guid.NewGuid(),
            ConversationId = conversationId,
            UploadedByUserId = teacherUserId,
            MessageId = messageId,
            Status = ChatAttachmentStatus.Attached,
            BucketName = "chat-bucket",
            ObjectKey = "chat/a/b/original.jpg",
            OriginalFileName = "photo.jpg",
            ContentType = "image/jpeg",
            MediaKind = ChatMediaKind.Image,
            SizeBytes = 12,
            Message = new ChatMessage
            {
                MessageId = messageId,
                ConversationId = conversationId,
                Sequence = 2,
                SenderUserId = teacherUserId,
                Kind = ChatMessageKind.User.ToString()
            }
        };

        SetupClass(classId, teacher);
        _repo.Setup(x => x.GetAttachmentByIdAsync(attachment.AttachmentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(attachment);
        _repo.Setup(x => x.GetConversationByIdAsync(conversationId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(ClassConversation(conversationId, classId));
        _repo.Setup(x => x.GetPeriodsForUserAsync(conversationId, teacherUserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([OpenPeriod(conversationId, teacherUserId)]);
        _repo.Setup(x => x.GetPeriodsAsync(conversationId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        _repo.Setup(x => x.ListHiddenMessageIdsAsync(conversationId, teacherUserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HashSet<Guid> { messageId });

        var act = () => CreateSut(teacher).OpenAttachmentContentAsync(attachment.AttachmentId, null, null);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    private CommunicationService CreateSut(User user)
    {
        var currentUser = MockCurrentUser.CreateAuthenticated(user.UserId).Object;
        _users.Setup(x => x.GetByIdWithProfilesAsync(user.UserId, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);

        return new CommunicationService(
            _repo.Object,
            _users.Object,
            _unitOfWork.Object,
            currentUser,
            _dateTime.Object,
            Mock.Of<IChatRealtimePublisher>(),
            Mock.Of<IChatAttachmentStorage>(),
            new ChatFileInspector(),
            Options.Create(new ChatStorageOptions { BucketName = "chat-bucket" }),
            new ListChatMessagesInputValidator(),
            new SendChatMessageInputValidator(),
            new UpdateChatReadStateInputValidator(),
            new ListChatAttachmentsInputValidator(),
            new ListChatLinksInputValidator(),
            Mock.Of<ILogger<CommunicationService>>(),
            _notifications.Object);
    }

    private void SetupSendable(ChatConversation conversation, Guid userId)
    {
        _repo.Setup(x => x.GetConversationForUpdateAsync(conversation.ConversationId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(conversation);
        _repo.Setup(x => x.GetMessageByClientIdAsync(
                conversation.ConversationId, userId, It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((ChatMessage?)null);
        _repo.Setup(x => x.GetPeriodsForUserAsync(conversation.ConversationId, userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([OpenPeriod(conversation.ConversationId, userId)]);
        _repo.Setup(x => x.GetPeriodsAsync(conversation.ConversationId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([OpenPeriod(conversation.ConversationId, userId)]);
        _repo.Setup(x => x.AddMessageAsync(It.IsAny<ChatMessage>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        _repo.Setup(x => x.AddOutboxAsync(It.IsAny<ChatOutbox>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
    }

    private void SetupClass(Guid classId, User teacher)
    {
        _repo.Setup(x => x.GetClassContextAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ChatClassContext(
                classId,
                "Toán 9A",
                "Toán",
                ClassStatus.Active.ToString(),
                teacher.TeacherProfile!.TeacherId,
                teacher.UserId,
                "Cô Lan"));
    }

    private static ChatConversation ClassConversation(Guid conversationId, Guid classId)
        => new()
        {
            ConversationId = conversationId,
            ClassId = classId,
            Kind = ChatConversationKind.Class.ToString(),
            Status = ChatConversationStatus.Open.ToString(),
            LastSequence = 4
        };

    private static ChatConversation DirectConversation(
        Guid conversationId,
        Guid classId,
        Guid teacherUserId,
        Guid studentUserId)
        => new()
        {
            ConversationId = conversationId,
            ClassId = classId,
            Kind = ChatConversationKind.Direct.ToString(),
            TeacherUserId = teacherUserId,
            StudentUserId = studentUserId,
            Status = ChatConversationStatus.Open.ToString(),
            LastSequence = 2
        };

    private static ChatMembershipPeriod OpenPeriod(Guid conversationId, Guid userId)
        => new()
        {
            ConversationId = conversationId,
            UserId = userId,
            StartSequence = 1,
            JoinedAt = DateTime.UtcNow
        };

    private static User CreateTeacherUser(Guid userId)
        => new()
        {
            UserId = userId,
            FullName = "Cô Lan",
            Role = new Role { RoleId = RoleNames.TeacherRoleId, RoleName = RoleNames.Teacher },
            TeacherProfile = new TeacherProfile { TeacherId = Guid.NewGuid(), UserId = userId }
        };
}
