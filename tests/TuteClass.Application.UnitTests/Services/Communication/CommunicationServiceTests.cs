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
using TuteClass.Infrastructure.FileStorage;
using TuteClass.Domain.Entities.Users;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.UnitTests.Services.Communication;

public sealed class CommunicationServiceTests
{
    private readonly Mock<ICommunicationRepository> _repo = new();
    private readonly Mock<IUserRepository> _users = new();
    private readonly Mock<IUnitOfWork> _unitOfWork = new();
    private readonly Mock<IDateTime> _dateTime = new();
    private readonly Mock<IChatRealtimePublisher> _realtime = new();
    private readonly DateTime _now = new(2026, 9, 15, 3, 0, 0, DateTimeKind.Utc);

    public CommunicationServiceTests()
    {
        _dateTime.Setup(x => x.UtcNow).Returns(_now);
        var transaction = new Mock<IApplicationTransaction>();
        transaction.Setup(x => x.CommitAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        transaction.Setup(x => x.RollbackAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        transaction.Setup(x => x.DisposeAsync()).Returns(ValueTask.CompletedTask);
        _unitOfWork
            .Setup(x => x.BeginTransactionAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(transaction.Object);
        _unitOfWork
            .Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(1);
    }

    [Fact]
    public async Task ListMessages_StudentCannotReadAnotherStudentsDirect()
    {
        var teacherUserId = Guid.NewGuid();
        var studentA = Guid.NewGuid();
        var studentB = Guid.NewGuid();
        var classId = Guid.NewGuid();
        var conversationId = Guid.NewGuid();
        var current = CreateStudentUser(studentA);

        SetupClass(classId, teacherUserId);
        _repo.Setup(x => x.GetConversationByIdAsync(conversationId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(DirectConversation(conversationId, classId, teacherUserId, studentB));
        _repo.Setup(x => x.GetPeriodsForUserAsync(conversationId, studentA, It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        var act = () => CreateSut(current).ListMessagesAsync(new ListChatMessagesInput(conversationId, null, null, 20));

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task SendMessage_PendingStudent_ThrowsNotFound()
    {
        var teacherUserId = Guid.NewGuid();
        var studentUserId = Guid.NewGuid();
        var classId = Guid.NewGuid();
        var conversationId = Guid.NewGuid();
        var student = CreateStudentUser(studentUserId);
        var conversation = ClassConversation(conversationId, classId);

        SetupClass(classId, teacherUserId);
        _repo.Setup(x => x.GetConversationForUpdateAsync(conversationId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(conversation);
        _repo.Setup(x => x.GetMessageByClientIdAsync(
                conversationId, studentUserId, It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((ChatMessage?)null);
        _repo.Setup(x => x.GetPeriodsForUserAsync(conversationId, studentUserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([OpenPeriod(conversationId, studentUserId)]);
        var studentProfile = student.StudentProfile ?? new StudentProfile { StudentId = Guid.NewGuid(), UserId = studentUserId };
        student.StudentProfile = studentProfile;
        _repo.Setup(x => x.GetEnrollmentContextAsync(classId, studentProfile.StudentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ChatEnrollmentContext(
                Guid.NewGuid(),
                studentProfile.StudentId,
                studentUserId,
                ClassStudentStatus.Pending.ToString()));

        var act = () => CreateSut(student).SendMessageAsync(
            new SendChatMessageInput(conversationId, Guid.NewGuid(), "Xin chào"));

        await act.Should().ThrowAsync<NotFoundException>();
        _repo.Verify(x => x.AddMessageAsync(It.IsAny<ChatMessage>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task SendMessage_SameClientMessageIdAndText_IsIdempotent()
    {
        var teacherUserId = Guid.NewGuid();
        var classId = Guid.NewGuid();
        var conversationId = Guid.NewGuid();
        var clientMessageId = Guid.NewGuid();
        var teacher = CreateTeacherUser(teacherUserId);
        var existing = new ChatMessage
        {
            MessageId = Guid.NewGuid(),
            ConversationId = conversationId,
            Sequence = 3,
            SenderUserId = teacherUserId,
            ClientMessageId = clientMessageId,
            Text = "Đã nhận",
            Kind = ChatMessageKind.User.ToString(),
            SentAt = _now,
            Sender = teacher
        };

        SetupClass(classId, teacherUserId);
        _repo.Setup(x => x.GetConversationForUpdateAsync(conversationId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(ClassConversation(conversationId, classId));
        _repo.Setup(x => x.GetMessageByClientIdAsync(
                conversationId, teacherUserId, clientMessageId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(existing);
        _repo.Setup(x => x.GetUserDirectoryAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, (string FullName, string RoleName)>
            {
                [teacherUserId] = (teacher.FullName, RoleNames.Teacher)
            });

        var result = await CreateSut(teacher).SendMessageAsync(
            new SendChatMessageInput(conversationId, clientMessageId, "Đã nhận"));

        result.MessageId.Should().Be(existing.MessageId);
        result.Text.Should().Be("Đã nhận");
        _repo.Verify(x => x.AddMessageAsync(It.IsAny<ChatMessage>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task SendMessage_SameClientMessageIdDifferentText_ThrowsConflict()
    {
        var teacherUserId = Guid.NewGuid();
        var classId = Guid.NewGuid();
        var conversationId = Guid.NewGuid();
        var clientMessageId = Guid.NewGuid();
        var teacher = CreateTeacherUser(teacherUserId);

        SetupClass(classId, teacherUserId);
        _repo.Setup(x => x.GetConversationForUpdateAsync(conversationId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(ClassConversation(conversationId, classId));
        _repo.Setup(x => x.GetMessageByClientIdAsync(
                conversationId, teacherUserId, clientMessageId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ChatMessage
            {
                ConversationId = conversationId,
                SenderUserId = teacherUserId,
                ClientMessageId = clientMessageId,
                Text = "Cũ"
            });

        var act = () => CreateSut(teacher).SendMessageAsync(
            new SendChatMessageInput(conversationId, clientMessageId, "Mới"));

        var ex = await act.Should().ThrowAsync<ConflictException>();
        ex.Which.Code.Should().Be("Chat.ClientMessageConflict");
    }

    [Fact]
    public async Task SendMessage_EnqueuesOutboxWithLatestSequence()
    {
        var teacherUserId = Guid.NewGuid();
        var classId = Guid.NewGuid();
        var conversationId = Guid.NewGuid();
        var teacher = CreateTeacherUser(teacherUserId);
        var conversation = ClassConversation(conversationId, classId);
        ChatOutbox? saved = null;

        SetupClass(classId, teacherUserId, teacher.TeacherProfile!.TeacherId);
        _repo.Setup(x => x.GetConversationForUpdateAsync(conversationId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(conversation);
        _repo.Setup(x => x.GetMessageByClientIdAsync(
                conversationId, teacherUserId, It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((ChatMessage?)null);
        _repo.Setup(x => x.GetPeriodsForUserAsync(conversationId, teacherUserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([OpenPeriod(conversationId, teacherUserId)]);
        _repo.Setup(x => x.GetPeriodsAsync(conversationId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([OpenPeriod(conversationId, teacherUserId)]);
        _repo.Setup(x => x.AddMessageAsync(It.IsAny<ChatMessage>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        _repo.Setup(x => x.AddOutboxAsync(It.IsAny<ChatOutbox>(), It.IsAny<CancellationToken>()))
            .Callback<ChatOutbox, CancellationToken>((item, _) => saved = item)
            .Returns(Task.CompletedTask);
        _repo.Setup(x => x.ListHiddenMessageIdsAsync(conversationId, teacherUserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HashSet<Guid>());
        _repo.Setup(x => x.GetUserDirectoryAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, (string FullName, string RoleName)>());

        var result = await CreateSut(teacher).SendMessageAsync(
            new SendChatMessageInput(conversationId, Guid.NewGuid(), "Xin chào"));

        result.Sequence.Should().Be(5);
        saved.Should().NotBeNull();
        saved!.EventType.Should().Be(ChatOutboxEventTypes.MessageCreated);
        saved.SchemaVersion.Should().Be(2);
        saved.PayloadJson.Should().Contain("\"latestSequence\":5");
        saved.PayloadJson.Should().Contain(result.MessageId.ToString());
    }

    [Fact]
    public async Task ProcessChatOutbox_PublishesConversationScopedChatChanged()
    {
        var userId = Guid.NewGuid();
        var conversationId = Guid.NewGuid();
        var eventId = Guid.NewGuid();
        var messageId = Guid.NewGuid();
        var claimId = Guid.NewGuid();
        var outboxId = Guid.NewGuid();
        var item = new ChatOutbox
        {
            ChatOutboxId = outboxId,
            EventId = eventId,
            ConversationId = conversationId,
            EventType = ChatOutboxEventTypes.MessageCreated,
            SchemaVersion = 2,
            RecipientUserIdsJson = System.Text.Json.JsonSerializer.Serialize(new[] { userId }),
            PayloadJson = System.Text.Json.JsonSerializer.Serialize(
                new { latestSequence = 9L, messageId },
                new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web)),
            Status = ChatOutboxStatus.Processing,
            ClaimId = claimId
        };
        _repo.Setup(x => x.GetOwnedOutboxAsync(outboxId, claimId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(item);

        await CreateSut(CreateTeacherUser(userId)).ProcessChatOutboxAsync(outboxId, claimId);

        _realtime.Verify(
            x => x.PublishChatChangedAsync(
                userId,
                It.Is<ChatChangedNotification>(notification =>
                    notification.EventId == eventId
                    && notification.ConversationId == conversationId
                    && notification.ChangeType == "message-created"
                    && notification.LatestSequence == 9
                    && notification.MessageId == messageId),
                It.IsAny<CancellationToken>()),
            Times.Once);
        item.Status.Should().Be(ChatOutboxStatus.Completed);
    }

    [Fact]
    public async Task ListMessages_HidesSequencesBeforeJoin()
    {
        var teacherUserId = Guid.NewGuid();
        var studentUserId = Guid.NewGuid();
        var classId = Guid.NewGuid();
        var conversationId = Guid.NewGuid();
        var student = CreateStudentUser(studentUserId);

        SetupClass(classId, teacherUserId);
        _repo.Setup(x => x.GetConversationByIdAsync(conversationId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(ClassConversation(conversationId, classId));
        _repo.Setup(x => x.GetPeriodsForUserAsync(conversationId, studentUserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                new ChatMembershipPeriod
                {
                    ConversationId = conversationId,
                    UserId = studentUserId,
                    StartSequence = 4,
                    JoinedAt = _now
                }
            ]);
        _repo.Setup(x => x.GetPeriodsAsync(conversationId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        _repo.Setup(x => x.ListMessagesAsync(conversationId, null, null, 50, It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                UserMessage(conversationId, teacherUserId, 1, "Trước khi vào lớp"),
                UserMessage(conversationId, teacherUserId, 4, "Sau khi duyệt")
            ]);
        _repo.Setup(x => x.GetUserDirectoryAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, (string FullName, string RoleName)>
            {
                [teacherUserId] = ("Cô Lan", RoleNames.Teacher)
            });

        var result = await CreateSut(student).ListMessagesAsync(
            new ListChatMessagesInput(conversationId, null, null, 50));

        result.Items.Should().ContainSingle();
        result.Items[0].Text.Should().Be("Sau khi duyệt");
        result.Items[0].Sequence.Should().Be(4);
    }

    [Fact]
    public async Task ListMessages_RevokedPeriod_ThrowsNotFound()
    {
        var teacherUserId = Guid.NewGuid();
        var studentUserId = Guid.NewGuid();
        var classId = Guid.NewGuid();
        var conversationId = Guid.NewGuid();
        var student = CreateStudentUser(studentUserId);

        SetupClass(classId, teacherUserId);
        _repo.Setup(x => x.GetConversationByIdAsync(conversationId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(ClassConversation(conversationId, classId));
        _repo.Setup(x => x.GetPeriodsForUserAsync(conversationId, studentUserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                new ChatMembershipPeriod
                {
                    ConversationId = conversationId,
                    UserId = studentUserId,
                    StartSequence = 1,
                    EndSequence = 8,
                    HistoryRevokedAt = _now,
                    ExitReason = ChatExitReason.Removed.ToString()
                }
            ]);

        var act = () => CreateSut(student).ListMessagesAsync(
            new ListChatMessagesInput(conversationId, null, null, 20));

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task ListClassConversations_DirectIncludesPeerAvatarUrl()
    {
        var teacher = CreateTeacherUser(Guid.NewGuid());
        var classId = Guid.NewGuid();
        var studentUserId = Guid.NewGuid();
        var studentId = Guid.NewGuid();
        var classConversation = ClassConversation(Guid.NewGuid(), classId);
        var directConversation = DirectConversation(Guid.NewGuid(), classId, teacher.UserId, studentUserId);
        var avatarUrl = "/uploads/avatars/minh.png";

        SetupClass(classId, teacher.UserId, teacher.TeacherProfile!.TeacherId, "/uploads/avatars/lan.png");
        _repo.Setup(x => x.GetClassConversationAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(classConversation);
        _repo.Setup(x => x.GetDirectConversationAsync(
                classId, teacher.UserId, studentUserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(directConversation);
        _repo.Setup(x => x.GetActiveStudentsAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([new ChatActiveStudentContext(studentId, studentUserId, Guid.NewGuid(), "Minh Anh", avatarUrl)]);
        _repo.Setup(x => x.GetConversationForUpdateAsync(classConversation.ConversationId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(classConversation);
        _repo.Setup(x => x.GetConversationForUpdateAsync(directConversation.ConversationId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(directConversation);
        _repo.Setup(x => x.GetConversationsForClassAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([classConversation, directConversation]);
        _repo.Setup(x => x.GetPeriodsForUserAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid conversationId, Guid userId, CancellationToken _) =>
                [OpenPeriod(conversationId, userId)]);
        _repo.Setup(x => x.GetPeriodsAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid conversationId, CancellationToken _) =>
                [OpenPeriod(conversationId, teacher.UserId)]);
        _repo.Setup(x => x.GetReadStateAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((ChatReadState?)null);
        _repo.Setup(x => x.ListUnreadSequencesAsync(
                It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<long>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        _repo.Setup(x => x.GetLastVisibleUserMessageAsync(
                It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((ChatMessage?)null);
        _repo.Setup(x => x.AddPeriodAsync(It.IsAny<ChatMembershipPeriod>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        _repo.Setup(x => x.AddConversationAsync(It.IsAny<ChatConversation>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        var result = await CreateSut(teacher).ListClassConversationsAsync(classId);

        var direct = result.Should().ContainSingle(item => item.ConversationId == directConversation.ConversationId).Subject;
        direct.PeerDisplayName.Should().Be("Minh Anh");
        direct.PeerAvatarUrl.Should().Be(avatarUrl);
        result.Should().ContainSingle(item => item.ConversationId == classConversation.ConversationId)
            .Which.PeerAvatarUrl.Should().BeNull();
    }

    private CommunicationService CreateSut(User user)
    {
        var currentUser = MockCurrentUser.CreateAuthenticated(user.UserId).Object;
        _repo.Setup(x => x.ListHiddenMessageIdsAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HashSet<Guid>());
        _users.Setup(x => x.GetByIdWithProfilesAsync(user.UserId, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);

        return new CommunicationService(
            _repo.Object,
            _users.Object,
            _unitOfWork.Object,
            currentUser,
            _dateTime.Object,
            _realtime.Object,
            Mock.Of<IChatAttachmentStorage>(),
            new ChatFileInspector(),
            Options.Create(new ChatStorageOptions
            {
                BucketName = "chat-bucket",
                Region = "ap-southeast-1",
                KeyPrefix = "chat/"
            }),
            new ListChatMessagesInputValidator(),
            new SendChatMessageInputValidator(),
            new UpdateChatReadStateInputValidator(),
            new ListChatAttachmentsInputValidator(),
            new ListChatLinksInputValidator(),
            Mock.Of<ILogger<CommunicationService>>(),
            Mock.Of<INotificationOutboxWriter>());
    }

    private void SetupClass(Guid classId, Guid teacherUserId, Guid? teacherId = null, string? teacherAvatarUrl = null)
    {
        _repo.Setup(x => x.GetClassContextAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ChatClassContext(
                classId,
                "Toán 9A",
                "Toán",
                ClassStatus.Active.ToString(),
                teacherId ?? Guid.NewGuid(),
                teacherUserId,
                "Cô Lan",
                teacherAvatarUrl));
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
            SentAt = _now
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
