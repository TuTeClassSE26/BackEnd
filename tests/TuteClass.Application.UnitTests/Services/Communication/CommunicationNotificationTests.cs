using FluentAssertions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;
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

public sealed class CommunicationNotificationTests
{
    private readonly Mock<ICommunicationRepository> _repo = new();
    private readonly Mock<IUserRepository> _users = new();
    private readonly Mock<IUnitOfWork> _unitOfWork = new();
    private readonly Mock<IDateTime> _dateTime = new();
    private readonly DateTime _now = new(2026, 9, 16, 16, 0, 0, DateTimeKind.Utc);

    public CommunicationNotificationTests()
    {
        _dateTime.Setup(x => x.UtcNow).Returns(_now);
        _unitOfWork.Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);
        _repo.Setup(x => x.GetUserPreferencesAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((ChatUserPreferences?)null);
        _repo.Setup(x => x.GetLastVisibleUserMessageAsync(
                It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((ChatMessage?)null);
        _repo.Setup(x => x.GetReadStateAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((ChatReadState?)null);
        _repo.Setup(x => x.GetUserDirectoryAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, (string FullName, string RoleName)>());
        _repo.Setup(x => x.AddPeriodAsync(It.IsAny<ChatMembershipPeriod>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        _repo.Setup(x => x.AddConversationAsync(It.IsAny<ChatConversation>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        _repo.Setup(x => x.AddUserPreferencesAsync(It.IsAny<ChatUserPreferences>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
    }

    [Fact]
    public async Task ListConversations_KeepsUnreadWhenDoNotDisturb()
    {
        var (teacher, classId, classConversation, _, studentUserId) = SetupTeacherGraph();
        _repo.Setup(x => x.GetUserPreferencesAsync(teacher.UserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ChatUserPreferences
            {
                UserId = teacher.UserId,
                SoundEnabled = false,
                DoNotDisturb = true
            });
        _repo.Setup(x => x.ListUnreadSequencesAsync(
                classConversation.ConversationId, teacher.UserId, 0, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<long> { 2, 3 });

        var result = await CreateSut(teacher).ListClassConversationsAsync(classId);

        var classItem = result.Should().ContainSingle(item => item.ConversationId == classConversation.ConversationId).Subject;
        classItem.UnreadCount.Should().Be(2);
        studentUserId.Should().NotBeEmpty();
    }

    [Fact]
    public async Task ListConversations_DoesNotCountSequencesOutsideMembership()
    {
        var (teacher, classId, classConversation, _, _) = SetupTeacherGraph();
        _repo.Setup(x => x.GetPeriodsAsync(classConversation.ConversationId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                new ChatMembershipPeriod
                {
                    ConversationId = classConversation.ConversationId,
                    UserId = teacher.UserId,
                    StartSequence = 1,
                    EndSequence = 4,
                    HistoryRevokedAt = null
                }
            ]);
        _repo.Setup(x => x.ListUnreadSequencesAsync(
                classConversation.ConversationId, teacher.UserId, 0, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<long> { 2, 3, 5 });

        var result = await CreateSut(teacher).ListClassConversationsAsync(classId);

        result.Should().ContainSingle(item =>
            item.ConversationId == classConversation.ConversationId
            && item.UnreadCount == 2);
    }

    [Fact]
    public async Task GetUnreadSummary_MapsAggregation_IndependentOfDnd()
    {
        var teacher = CreateTeacherUser(Guid.NewGuid());
        var classId = Guid.NewGuid();
        _repo.Setup(x => x.GetUserPreferencesAsync(teacher.UserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ChatUserPreferences { UserId = teacher.UserId, DoNotDisturb = true });
        _repo.Setup(x => x.GetUnreadSummaryAsync(teacher.UserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                new ChatUnreadClassDto(classId, "Toán 9A", 4)
            ]);

        var result = await CreateSut(teacher).GetUnreadSummaryAsync();

        result.TotalUnread.Should().Be(4);
        result.Classes.Should().ContainSingle(item => item.ClassId == classId && item.UnreadCount == 4);
    }

    [Fact]
    public async Task GetUserPreferences_ReturnsDisabledDefaultsWhenMissing()
    {
        var teacher = CreateTeacherUser(Guid.NewGuid());

        var result = await CreateSut(teacher).GetUserPreferencesAsync();

        result.SoundEnabled.Should().BeFalse();
        result.DoNotDisturb.Should().BeFalse();
    }

    private (User Teacher, Guid ClassId, ChatConversation ClassConversation, ChatConversation DirectConversation, Guid StudentUserId)
        SetupTeacherGraph()
    {
        var teacher = CreateTeacherUser(Guid.NewGuid());
        var classId = Guid.NewGuid();
        var studentUserId = Guid.NewGuid();
        var classConversation = ClassConversation(Guid.NewGuid(), classId);
        var directConversation = DirectConversation(Guid.NewGuid(), classId, teacher.UserId, studentUserId);
        var student = new ChatActiveStudentContext(Guid.NewGuid(), studentUserId, Guid.NewGuid(), "Minh");

        SetupClass(classId, teacher.UserId, teacher.TeacherProfile!.TeacherId);
        _repo.Setup(x => x.GetClassConversationAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(classConversation);
        _repo.Setup(x => x.GetDirectConversationAsync(
                classId, teacher.UserId, studentUserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(directConversation);
        _repo.Setup(x => x.GetActiveStudentsAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([student]);
        _repo.Setup(x => x.GetConversationForUpdateAsync(classConversation.ConversationId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(classConversation);
        _repo.Setup(x => x.GetConversationForUpdateAsync(directConversation.ConversationId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(directConversation);
        _repo.Setup(x => x.GetConversationsForClassAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([classConversation, directConversation]);
        _repo.Setup(x => x.GetPeriodsForUserAsync(
                It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid conversationId, Guid userId, CancellationToken _) =>
                [OpenPeriod(conversationId, userId)]);
        _repo.Setup(x => x.GetPeriodsAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid conversationId, CancellationToken _) =>
                [OpenPeriod(conversationId, teacher.UserId)]);
        _repo.Setup(x => x.ListUnreadSequencesAsync(
                It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<long>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        return (teacher, classId, classConversation, directConversation, studentUserId);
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

    private void SetupClass(Guid classId, Guid teacherUserId, Guid? teacherId = null)
    {
        _repo.Setup(x => x.GetClassContextAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ChatClassContext(
                classId,
                "Toán 9A",
                "Toán",
                ClassStatus.Active.ToString(),
                teacherId ?? Guid.NewGuid(),
                teacherUserId,
                "Cô Lan"));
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
            LastSequence = 3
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
