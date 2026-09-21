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

public sealed class CommunicationMembershipTests
{
    private readonly Mock<ICommunicationRepository> _repo = new();
    private readonly Mock<IUserRepository> _users = new();
    private readonly Mock<IUnitOfWork> _unitOfWork = new();
    private readonly Mock<IDateTime> _dateTime = new();
    private readonly DateTime _now = new(2026, 9, 16, 22, 0, 0, DateTimeKind.Utc);

    public CommunicationMembershipTests()
    {
        _dateTime.Setup(x => x.UtcNow).Returns(_now);
        _unitOfWork.Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);
        _repo.Setup(x => x.GetPeriodsForUserAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        _repo.Setup(x => x.GetPeriodsAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        _repo.Setup(x => x.AddOutboxAsync(It.IsAny<ChatOutbox>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        _repo.Setup(x => x.AddPeriodAsync(It.IsAny<ChatMembershipPeriod>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        _repo.Setup(x => x.AddConversationAsync(It.IsAny<ChatConversation>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
    }

    [Fact]
    public async Task OnStudentRemoved_LocksConversationAndRevokesHistory()
    {
        var teacherUserId = Guid.NewGuid();
        var studentUserId = Guid.NewGuid();
        var classId = Guid.NewGuid();
        var conversation = ClassConversation(Guid.NewGuid(), classId);
        var period = OpenPeriod(conversation.ConversationId, studentUserId);

        SetupClass(classId, teacherUserId);
        _repo.Setup(x => x.GetClassConversationAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(conversation);
        _repo.Setup(x => x.GetDirectConversationAsync(
                classId, teacherUserId, studentUserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((ChatConversation?)null);
        _repo.Setup(x => x.GetConversationForUpdateAsync(conversation.ConversationId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(conversation);
        _repo.Setup(x => x.GetPeriodsForUserAsync(conversation.ConversationId, studentUserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([period]);

        await CreateSut().OnStudentRemovedAsync(classId, studentUserId);

        period.EndSequence.Should().Be(conversation.LastSequence + 1);
        period.ExitReason.Should().Be(ChatExitReason.Removed.ToString());
        period.HistoryRevokedAt.Should().Be(_now);
        _repo.Verify(
            x => x.GetConversationForUpdateAsync(conversation.ConversationId, It.IsAny<CancellationToken>()),
            Times.AtLeastOnce);
    }

    [Fact]
    public async Task OnStudentLeft_ClosesOpenPeriodWithoutRevoke()
    {
        var teacherUserId = Guid.NewGuid();
        var studentUserId = Guid.NewGuid();
        var classId = Guid.NewGuid();
        var conversation = ClassConversation(Guid.NewGuid(), classId);
        var period = OpenPeriod(conversation.ConversationId, studentUserId);

        SetupClass(classId, teacherUserId);
        _repo.Setup(x => x.GetClassConversationAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(conversation);
        _repo.Setup(x => x.GetDirectConversationAsync(
                classId, teacherUserId, studentUserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((ChatConversation?)null);
        _repo.Setup(x => x.GetConversationForUpdateAsync(conversation.ConversationId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(conversation);
        _repo.Setup(x => x.GetPeriodsForUserAsync(conversation.ConversationId, studentUserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([period]);

        await CreateSut().OnStudentLeftAsync(classId, studentUserId);

        period.EndSequence.Should().Be(conversation.LastSequence + 1);
        period.ExitReason.Should().Be(ChatExitReason.Left.ToString());
        period.HistoryRevokedAt.Should().BeNull();
    }

    [Fact]
    public async Task Reconcile_DoesNotClearRevokedHistory_AndOpensNewPeriodForActiveStudent()
    {
        var teacherUserId = Guid.NewGuid();
        var studentUserId = Guid.NewGuid();
        var classId = Guid.NewGuid();
        var classStudentId = Guid.NewGuid();
        var conversation = ClassConversation(Guid.NewGuid(), classId);
        var revoked = new ChatMembershipPeriod
        {
            ConversationId = conversation.ConversationId,
            UserId = studentUserId,
            ClassStudentId = classStudentId,
            StartSequence = 1,
            EndSequence = 8,
            JoinedAt = _now.AddDays(-10),
            ExitedAt = _now.AddDays(-1),
            ExitReason = ChatExitReason.Removed.ToString(),
            HistoryRevokedAt = _now.AddDays(-1)
        };
        var added = new List<ChatMembershipPeriod>();

        SetupClass(classId, teacherUserId);
        _repo.Setup(x => x.ListClassKindConversationsAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([conversation]);
        _repo.Setup(x => x.GetActiveStudentsAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                new ChatActiveStudentContext(Guid.NewGuid(), studentUserId, classStudentId, "Học sinh")
            ]);
        _repo.Setup(x => x.GetClassConversationAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(conversation);
        _repo.Setup(x => x.GetDirectConversationAsync(
                classId, teacherUserId, studentUserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((ChatConversation?)null);
        _repo.Setup(x => x.GetConversationForUpdateAsync(conversation.ConversationId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(conversation);
        _repo.Setup(x => x.GetPeriodsForUserAsync(conversation.ConversationId, studentUserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([revoked]);
        _repo.Setup(x => x.GetPeriodsAsync(conversation.ConversationId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([revoked]);
        _repo.Setup(x => x.GetConversationsForClassAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([conversation]);
        _repo.Setup(x => x.AddPeriodAsync(It.IsAny<ChatMembershipPeriod>(), It.IsAny<CancellationToken>()))
            .Callback<ChatMembershipPeriod, CancellationToken>((period, _) => added.Add(period))
            .Returns(Task.CompletedTask);

        await CreateSut().ReconcileChatMembershipAsync();

        revoked.HistoryRevokedAt.Should().Be(_now.AddDays(-1));
        added.Should().Contain(period =>
            period.UserId == studentUserId
            && period.ConversationId == conversation.ConversationId
            && period.HistoryRevokedAt == null
            && period.EndSequence == null);
        _unitOfWork.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Reconcile_ClosesStaleOpenPeriodWithoutRevoking()
    {
        var teacherUserId = Guid.NewGuid();
        var leftoverUserId = Guid.NewGuid();
        var classId = Guid.NewGuid();
        var conversation = ClassConversation(Guid.NewGuid(), classId);
        var leftover = OpenPeriod(conversation.ConversationId, leftoverUserId);

        SetupClass(classId, teacherUserId);
        _repo.Setup(x => x.ListClassKindConversationsAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([conversation]);
        _repo.Setup(x => x.GetActiveStudentsAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        _repo.Setup(x => x.GetClassConversationAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(conversation);
        _repo.Setup(x => x.GetConversationForUpdateAsync(conversation.ConversationId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(conversation);
        _repo.Setup(x => x.GetConversationsForClassAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([conversation]);
        _repo.Setup(x => x.GetPeriodsAsync(conversation.ConversationId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([leftover]);

        await CreateSut().ReconcileChatMembershipAsync();

        leftover.EndSequence.Should().Be(conversation.LastSequence + 1);
        leftover.HistoryRevokedAt.Should().BeNull();
        leftover.ExitReason.Should().BeNull();
    }

    private CommunicationService CreateSut()
    {
        var currentUser = MockCurrentUser.CreateAuthenticated(Guid.NewGuid()).Object;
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

    private void SetupClass(Guid classId, Guid teacherUserId)
    {
        _repo.Setup(x => x.GetClassContextAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ChatClassContext(
                classId,
                "Toán 9A",
                "Toán",
                ClassStatus.Active.ToString(),
                Guid.NewGuid(),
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
            LastSequence = 4
        };

    private static ChatMembershipPeriod OpenPeriod(Guid conversationId, Guid userId)
        => new()
        {
            ConversationId = conversationId,
            UserId = userId,
            StartSequence = 1,
            JoinedAt = DateTime.UtcNow
        };
}
