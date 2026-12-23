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

public sealed class CommunicationPinTests
{
    private readonly Mock<ICommunicationRepository> _repo = new();
    private readonly Mock<IUserRepository> _users = new();
    private readonly Mock<IUnitOfWork> _unitOfWork = new();
    private readonly Mock<IDateTime> _dateTime = new();
    private readonly DateTime _now = new(2026, 9, 16, 8, 0, 0, DateTimeKind.Utc);

    public CommunicationPinTests()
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
        _repo.Setup(x => x.ListActivePinsAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        _repo.Setup(x => x.GetUserDirectoryAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, (string FullName, string RoleName)>());
    }

    [Fact]
    public async Task Pin_ClassTeacher_Succeeds()
    {
        var teacherUserId = Guid.NewGuid();
        var classId = Guid.NewGuid();
        var conversationId = Guid.NewGuid();
        var messageId = Guid.NewGuid();
        var teacher = CreateTeacherUser(teacherUserId);
        var conversation = ClassConversation(conversationId, classId);
        var message = UserMessage(conversationId, teacherUserId, 2, "Ghim tôi");
        message.MessageId = messageId;
        ChatMessagePin? saved = null;

        SetupClass(classId, teacher);
        SetupSendable(conversation, teacherUserId);
        _repo.Setup(x => x.GetMessageForUpdateAsync(conversationId, messageId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(message);
        _repo.Setup(x => x.GetActivePinByMessageAsync(conversationId, messageId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((ChatMessagePin?)null);
        _repo.Setup(x => x.AddPinAsync(It.IsAny<ChatMessagePin>(), It.IsAny<CancellationToken>()))
            .Callback<ChatMessagePin, CancellationToken>((pin, _) => saved = pin)
            .Returns(Task.CompletedTask);

        var result = await CreateSut(teacher).PinMessageAsync(new ChatMessageActionInput(conversationId, messageId));

        saved.Should().NotBeNull();
        saved!.Slot.Should().Be(1);
        saved.MessageId.Should().Be(messageId);
        result.MessageId.Should().Be(messageId);
        result.CanUnpin.Should().BeTrue();
        _repo.Verify(x => x.AddOutboxAsync(
            It.Is<ChatOutbox>(item => item.EventType == ChatOutboxEventTypes.MessagePinned),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Pin_ClassStudent_Succeeds()
    {
        var teacherUserId = Guid.NewGuid();
        var studentUserId = Guid.NewGuid();
        var classId = Guid.NewGuid();
        var conversationId = Guid.NewGuid();
        var messageId = Guid.NewGuid();
        var teacher = CreateTeacherUser(teacherUserId);
        var student = CreateStudentUser(studentUserId);
        var conversation = ClassConversation(conversationId, classId);
        var message = UserMessage(conversationId, teacherUserId, 3, "Tin lớp");
        message.MessageId = messageId;

        SetupClass(classId, teacher);
        SetupSendable(conversation, studentUserId);
        SetupStudentEnrollment(classId, student);
        _repo.Setup(x => x.GetMessageForUpdateAsync(conversationId, messageId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(message);
        _repo.Setup(x => x.GetActivePinByMessageAsync(conversationId, messageId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((ChatMessagePin?)null);

        var result = await CreateSut(student).PinMessageAsync(new ChatMessageActionInput(conversationId, messageId));

        result.MessageId.Should().Be(messageId);
        _repo.Verify(x => x.AddPinAsync(It.IsAny<ChatMessagePin>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Pin_DirectStudent_Succeeds()
    {
        var teacherUserId = Guid.NewGuid();
        var studentUserId = Guid.NewGuid();
        var classId = Guid.NewGuid();
        var conversationId = Guid.NewGuid();
        var messageId = Guid.NewGuid();
        var teacher = CreateTeacherUser(teacherUserId);
        var student = CreateStudentUser(studentUserId);
        var conversation = DirectConversation(conversationId, classId, teacherUserId, studentUserId);
        var message = UserMessage(conversationId, teacherUserId, 1, "1-1");
        message.MessageId = messageId;

        SetupClass(classId, teacher);
        SetupSendable(conversation, studentUserId);
        SetupStudentEnrollment(classId, student);
        _repo.Setup(x => x.GetActiveStudentsAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                new ChatActiveStudentContext(
                    student.StudentProfile?.StudentId ?? Guid.NewGuid(),
                    studentUserId,
                    Guid.NewGuid(),
                    "Minh")
            ]);
        _repo.Setup(x => x.GetMessageForUpdateAsync(conversationId, messageId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(message);
        _repo.Setup(x => x.GetActivePinByMessageAsync(conversationId, messageId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((ChatMessagePin?)null);

        var result = await CreateSut(student).PinMessageAsync(new ChatMessageActionInput(conversationId, messageId));

        result.MessageId.Should().Be(messageId);
    }

    [Fact]
    public async Task Pin_AlreadyPinned_IsIdempotent()
    {
        var teacherUserId = Guid.NewGuid();
        var classId = Guid.NewGuid();
        var conversationId = Guid.NewGuid();
        var messageId = Guid.NewGuid();
        var pinId = Guid.NewGuid();
        var teacher = CreateTeacherUser(teacherUserId);
        var conversation = ClassConversation(conversationId, classId);
        var message = UserMessage(conversationId, teacherUserId, 2, "Đã ghim");
        message.MessageId = messageId;
        var existing = new ChatMessagePin
        {
            MessagePinId = pinId,
            ConversationId = conversationId,
            MessageId = messageId,
            Slot = 2,
            PinnedByUserId = teacherUserId,
            PinnedAt = _now.AddMinutes(-5),
            Message = message
        };

        SetupClass(classId, teacher);
        SetupSendable(conversation, teacherUserId);
        _repo.Setup(x => x.GetMessageForUpdateAsync(conversationId, messageId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(message);
        _repo.Setup(x => x.GetActivePinByMessageAsync(conversationId, messageId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(existing);

        var result = await CreateSut(teacher).PinMessageAsync(new ChatMessageActionInput(conversationId, messageId));

        result.PinId.Should().Be(pinId);
        _repo.Verify(x => x.AddPinAsync(It.IsAny<ChatMessagePin>(), It.IsAny<CancellationToken>()), Times.Never);
        _repo.Verify(x => x.AddOutboxAsync(It.IsAny<ChatOutbox>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Pin_FourthMessage_ThrowsPinLimitReached()
    {
        var teacherUserId = Guid.NewGuid();
        var classId = Guid.NewGuid();
        var conversationId = Guid.NewGuid();
        var messageId = Guid.NewGuid();
        var teacher = CreateTeacherUser(teacherUserId);
        var conversation = ClassConversation(conversationId, classId);
        var message = UserMessage(conversationId, teacherUserId, 8, "Thứ tư");
        message.MessageId = messageId;

        SetupClass(classId, teacher);
        SetupSendable(conversation, teacherUserId);
        _repo.Setup(x => x.GetMessageForUpdateAsync(conversationId, messageId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(message);
        _repo.Setup(x => x.GetActivePinByMessageAsync(conversationId, messageId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((ChatMessagePin?)null);
        _repo.Setup(x => x.ListActivePinsAsync(conversationId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                Pin(conversationId, Guid.NewGuid(), 1),
                Pin(conversationId, Guid.NewGuid(), 2),
                Pin(conversationId, Guid.NewGuid(), 3)
            ]);

        var act = () => CreateSut(teacher).PinMessageAsync(new ChatMessageActionInput(conversationId, messageId));

        var ex = await act.Should().ThrowAsync<ConflictException>();
        ex.Which.Code.Should().Be("Chat.PinLimitReached");
        _repo.Verify(x => x.AddPinAsync(It.IsAny<ChatMessagePin>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Pin_StudentWithoutSend_ThrowsNotFound()
    {
        var teacherUserId = Guid.NewGuid();
        var studentUserId = Guid.NewGuid();
        var classId = Guid.NewGuid();
        var conversationId = Guid.NewGuid();
        var teacher = CreateTeacherUser(teacherUserId);
        var student = CreateStudentUser(studentUserId);
        var conversation = ClassConversation(conversationId, classId);

        SetupClass(classId, teacher);
        _repo.Setup(x => x.GetConversationForUpdateAsync(conversationId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(conversation);
        _repo.Setup(x => x.GetPeriodsForUserAsync(conversationId, studentUserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                new ChatMembershipPeriod
                {
                    ConversationId = conversationId,
                    UserId = studentUserId,
                    StartSequence = 1,
                    EndSequence = 4,
                    JoinedAt = _now.AddDays(-2)
                }
            ]);

        var act = () => CreateSut(student).PinMessageAsync(new ChatMessageActionInput(conversationId, Guid.NewGuid()));

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task Recall_PinnedMessage_UnpinsInSameTransaction()
    {
        var teacherUserId = Guid.NewGuid();
        var classId = Guid.NewGuid();
        var conversationId = Guid.NewGuid();
        var messageId = Guid.NewGuid();
        var teacher = CreateTeacherUser(teacherUserId);
        var conversation = ClassConversation(conversationId, classId);
        var message = UserMessage(conversationId, teacherUserId, 4, "Thu hồi");
        message.MessageId = messageId;
        var pin = new ChatMessagePin
        {
            MessagePinId = Guid.NewGuid(),
            ConversationId = conversationId,
            MessageId = messageId,
            Slot = 1,
            PinnedByUserId = teacherUserId,
            PinnedAt = _now.AddMinutes(-1),
            Message = message
        };

        SetupClass(classId, teacher);
        SetupSendable(conversation, teacherUserId);
        _repo.Setup(x => x.GetMessageForUpdateAsync(conversationId, messageId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(message);
        _repo.Setup(x => x.GetActivePinByMessageAsync(conversationId, messageId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(pin);

        await CreateSut(teacher).RecallMessageAsync(new ChatMessageActionInput(conversationId, messageId));

        message.RetractedAt.Should().Be(_now);
        pin.IsDeleted.Should().BeTrue();
        pin.UnpinnedAt.Should().Be(_now);
        pin.UnpinnedByUserId.Should().Be(teacherUserId);
        _repo.Verify(x => x.AddOutboxAsync(
            It.Is<ChatOutbox>(item => item.EventType == ChatOutboxEventTypes.MessageUnpinned),
            It.IsAny<CancellationToken>()), Times.Once);
        _repo.Verify(x => x.AddOutboxAsync(
            It.Is<ChatOutbox>(item => item.EventType == ChatOutboxEventTypes.MessageRecalled),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Unpin_IdempotentWhenAlreadyRemoved()
    {
        var teacherUserId = Guid.NewGuid();
        var classId = Guid.NewGuid();
        var conversationId = Guid.NewGuid();
        var pinId = Guid.NewGuid();
        var teacher = CreateTeacherUser(teacherUserId);
        var conversation = ClassConversation(conversationId, classId);
        var pin = new ChatMessagePin
        {
            MessagePinId = pinId,
            ConversationId = conversationId,
            MessageId = Guid.NewGuid(),
            Slot = 1,
            IsDeleted = true,
            UnpinnedAt = _now.AddMinutes(-1)
        };

        SetupClass(classId, teacher);
        SetupSendable(conversation, teacherUserId);
        _repo.Setup(x => x.GetPinByIdAsync(conversationId, pinId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(pin);

        await CreateSut(teacher).UnpinMessageAsync(new ChatPinActionInput(conversationId, pinId));

        _repo.Verify(x => x.AddOutboxAsync(It.IsAny<ChatOutbox>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ListPins_HiddenForManager_ReturnsPlaceholder()
    {
        var teacherUserId = Guid.NewGuid();
        var classId = Guid.NewGuid();
        var conversationId = Guid.NewGuid();
        var messageId = Guid.NewGuid();
        var pinId = Guid.NewGuid();
        var teacher = CreateTeacherUser(teacherUserId);
        var conversation = ClassConversation(conversationId, classId);
        var message = UserMessage(conversationId, teacherUserId, 2, "Bí mật");
        message.MessageId = messageId;

        SetupClass(classId, teacher);
        _repo.Setup(x => x.GetConversationByIdAsync(conversationId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(conversation);
        _repo.Setup(x => x.GetPeriodsForUserAsync(conversationId, teacherUserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([OpenPeriod(conversationId, teacherUserId)]);
        _repo.Setup(x => x.GetPeriodsAsync(conversationId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([OpenPeriod(conversationId, teacherUserId)]);
        _repo.Setup(x => x.ListHiddenMessageIdsAsync(conversationId, teacherUserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HashSet<Guid> { messageId });
        _repo.Setup(x => x.ListActivePinsAsync(conversationId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                new ChatMessagePin
                {
                    MessagePinId = pinId,
                    ConversationId = conversationId,
                    MessageId = messageId,
                    Slot = 1,
                    PinnedAt = _now,
                    Message = message
                }
            ]);

        var result = await CreateSut(teacher).ListPinnedMessagesAsync(conversationId);

        result.Items.Should().ContainSingle();
        result.Items[0].IsHiddenPlaceholder.Should().BeTrue();
        result.Items[0].MessageId.Should().BeNull();
        result.Items[0].Preview.Should().Be("Tin nhắn bạn đã xóa");
        result.Items[0].CanUnpin.Should().BeTrue();
        result.CanManagePins.Should().BeTrue();
        result.PinLimit.Should().Be(3);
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
            Mock.Of<INotificationOutboxWriter>());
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

    private void SetupSendable(ChatConversation conversation, Guid userId)
    {
        _repo.Setup(x => x.GetConversationForUpdateAsync(conversation.ConversationId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(conversation);
        _repo.Setup(x => x.GetPeriodsForUserAsync(conversation.ConversationId, userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([OpenPeriod(conversation.ConversationId, userId)]);
        _repo.Setup(x => x.GetPeriodsAsync(conversation.ConversationId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([OpenPeriod(conversation.ConversationId, userId)]);
    }

    private void SetupStudentEnrollment(Guid classId, User student)
    {
        _repo.Setup(x => x.GetEnrollmentContextAsync(
                classId,
                student.StudentProfile!.StudentId,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ChatEnrollmentContext(
                Guid.NewGuid(),
                student.StudentProfile!.StudentId,
                student.UserId,
                ClassStudentStatus.Active.ToString()));
    }

    private static ChatConversation ClassConversation(Guid conversationId, Guid classId)
        => new()
        {
            ConversationId = conversationId,
            ClassId = classId,
            Kind = ChatConversationKind.Class.ToString(),
            Status = ChatConversationStatus.Open.ToString(),
            LastSequence = 8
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

    private ChatMessage UserMessage(Guid conversationId, Guid senderUserId, long sequence, string text)
        => new()
        {
            MessageId = Guid.NewGuid(),
            ConversationId = conversationId,
            Sequence = sequence,
            SenderUserId = senderUserId,
            ClientMessageId = Guid.NewGuid(),
            Text = text,
            Kind = ChatMessageKind.User.ToString(),
            SentAt = _now,
            Sender = new User { UserId = senderUserId, FullName = "Cô Lan" }
        };

    private static ChatMessagePin Pin(Guid conversationId, Guid messageId, int slot)
        => new()
        {
            MessagePinId = Guid.NewGuid(),
            ConversationId = conversationId,
            MessageId = messageId,
            Slot = slot,
            PinnedAt = DateTime.UtcNow
        };

    private static User CreateTeacherUser(Guid userId)
        => new()
        {
            UserId = userId,
            FullName = "Cô Lan",
            Role = new Role { RoleId = RoleNames.TeacherRoleId, RoleName = RoleNames.Teacher },
            TeacherProfile = new TeacherProfile { TeacherId = Guid.NewGuid(), UserId = userId }
        };

    private static User CreateStudentUser(Guid userId)
        => new()
        {
            UserId = userId,
            FullName = "Minh",
            Role = new Role { RoleId = RoleNames.StudentRoleId, RoleName = RoleNames.Student },
            StudentProfile = new StudentProfile { StudentId = Guid.NewGuid(), UserId = userId }
        };
}
