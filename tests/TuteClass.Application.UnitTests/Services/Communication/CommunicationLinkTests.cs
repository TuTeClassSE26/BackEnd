using FluentAssertions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.Communication;
using TuteClass.Application.Services.Communication.Helpers;
using TuteClass.Application.Services.Communication.Models;
using TuteClass.Application.Services.Communication.Validators;
using TuteClass.Application.UnitTests.TestHelpers;
using TuteClass.Domain.Entities.Communication;
using TuteClass.Domain.Entities.Users;
using TuteClass.Domain.Enums;
using TuteClass.Infrastructure.FileStorage;

namespace TuteClass.Application.UnitTests.Services.Communication;

public sealed class CommunicationLinkTests
{
    private readonly Mock<ICommunicationRepository> _repo = new();
    private readonly Mock<IUserRepository> _users = new();
    private readonly Mock<IUnitOfWork> _unitOfWork = new();
    private readonly Mock<IDateTime> _dateTime = new();
    private readonly DateTime _now = new(2026, 9, 16, 8, 0, 0, DateTimeKind.Utc);

    public CommunicationLinkTests()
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
        _repo.Setup(x => x.ListMessagesMissingLinksAsync(It.IsAny<Guid>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        _repo.Setup(x => x.GetUserDirectoryAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, (string FullName, string RoleName)>());
    }

    [Fact]
    public async Task SendMessage_PersistsExtractedHttpLinks()
    {
        var (teacher, conversation) = SetupSendableTeacher();
        ChatMessageLink? saved = null;
        _repo.Setup(x => x.GetMessageByClientIdAsync(
                conversation.ConversationId, teacher.UserId, It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((ChatMessage?)null);
        _repo.Setup(x => x.GetPeriodsAsync(conversation.ConversationId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                new ChatMembershipPeriod
                {
                    ConversationId = conversation.ConversationId,
                    UserId = teacher.UserId,
                    StartSequence = 1,
                    JoinedAt = _now
                }
            ]);
        _repo.Setup(x => x.AddMessageAsync(It.IsAny<ChatMessage>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        _repo.Setup(x => x.AddOutboxAsync(It.IsAny<ChatOutbox>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        _repo.Setup(x => x.AddMessageLinkAsync(It.IsAny<ChatMessageLink>(), It.IsAny<CancellationToken>()))
            .Callback<ChatMessageLink, CancellationToken>((link, _) => saved = link)
            .Returns(Task.CompletedTask);

        await CreateSut(teacher).SendMessageAsync(
            new SendChatMessageInput(
                conversation.ConversationId,
                Guid.NewGuid(),
                "Xem https://drive.google.com/file/Usecase.drawio"));

        saved.Should().NotBeNull();
        saved!.Url.Should().Be("https://drive.google.com/file/Usecase.drawio");
        saved.Host.Should().Be("drive.google.com");
        saved.Title.Should().Be("Usecase.drawio");
        saved.ConversationId.Should().Be(conversation.ConversationId);
    }

    [Fact]
    public async Task ListLinks_ReturnsNewestFirstAndSkipsHiddenPeriod()
    {
        var teacherUserId = Guid.NewGuid();
        var studentUserId = Guid.NewGuid();
        var classId = Guid.NewGuid();
        var conversationId = Guid.NewGuid();
        var student = CreateStudentUser(studentUserId);
        var conversation = new ChatConversation
        {
            ConversationId = conversationId,
            ClassId = classId,
            Kind = ChatConversationKind.Class.ToString(),
            Status = ChatConversationStatus.Open.ToString(),
            LastSequence = 20
        };
        SetupClass(classId, teacherUserId, Guid.NewGuid());
        _repo.Setup(x => x.GetConversationByIdAsync(conversationId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(conversation);
        _repo.Setup(x => x.GetPeriodsForUserAsync(conversationId, studentUserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                new ChatMembershipPeriod
                {
                    ConversationId = conversationId,
                    UserId = studentUserId,
                    StartSequence = 10,
                    JoinedAt = _now
                }
            ]);
        var hidden = LinkRow(conversationId, teacherUserId, 4, "https://old.example/a");
        var visible = LinkRow(conversationId, teacherUserId, 12, "https://new.example/b");
        _repo.Setup(x => x.ListMessageLinksAsync(
                conversationId, null, 40, It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([visible, hidden]);
        _repo.Setup(x => x.GetUserDirectoryAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, (string FullName, string RoleName)>
            {
                [teacherUserId] = ("Cô Lan", RoleNames.Teacher)
            });

        var result = await CreateSut(student).ListLinksAsync(new ListChatLinksInput(conversationId, null, null));

        result.Items.Should().ContainSingle(item => item.Url == "https://new.example/b");
        result.Items.Should().NotContain(item => item.Url == "https://old.example/a");
        result.Items[0].SenderDisplayName.Should().Be("Cô Lan");
        result.HasMore.Should().BeFalse();
    }

    [Fact]
    public async Task ListLinks_BackfillsMissingRowsThenLists()
    {
        var (teacher, conversation) = SetupSendableTeacher();
        var pending = new ChatMessage
        {
            MessageId = Guid.NewGuid(),
            ConversationId = conversation.ConversationId,
            Sequence = 3,
            SenderUserId = teacher.UserId,
            Text = "https://jenkins.example.com/job",
            SentAt = _now,
            Kind = ChatMessageKind.User.ToString()
        };
        ChatMessageLink? backfilled = null;
        _repo.Setup(x => x.GetConversationByIdAsync(conversation.ConversationId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(conversation);
        _repo.Setup(x => x.GetPeriodsForUserAsync(conversation.ConversationId, teacher.UserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                new ChatMembershipPeriod
                {
                    ConversationId = conversation.ConversationId,
                    UserId = teacher.UserId,
                    StartSequence = 1,
                    JoinedAt = _now
                }
            ]);
        _repo.Setup(x => x.ListMessagesMissingLinksAsync(
                conversation.ConversationId, 50, It.IsAny<CancellationToken>()))
            .ReturnsAsync([pending]);
        _repo.Setup(x => x.AddMessageLinkAsync(It.IsAny<ChatMessageLink>(), It.IsAny<CancellationToken>()))
            .Callback<ChatMessageLink, CancellationToken>((link, _) => backfilled = link)
            .Returns(Task.CompletedTask);
        _repo.Setup(x => x.ListMessageLinksAsync(
                conversation.ConversationId, null, 40, It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([LinkRow(conversation.ConversationId, teacher.UserId, 3, pending.Text!)]);

        var result = await CreateSut(teacher).ListLinksAsync(
            new ListChatLinksInput(conversation.ConversationId, null, null));

        backfilled.Should().NotBeNull();
        backfilled!.Url.Should().Be("https://jenkins.example.com/job");
        backfilled.Title.Should().Be("job");
        _unitOfWork.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.AtLeastOnce);
        result.Items.Should().ContainSingle(item => item.Url == pending.Text);
    }

    private (User Teacher, ChatConversation Conversation) SetupSendableTeacher()
    {
        var teacherUserId = Guid.NewGuid();
        var classId = Guid.NewGuid();
        var conversationId = Guid.NewGuid();
        var teacher = CreateTeacherUser(teacherUserId);
        var conversation = new ChatConversation
        {
            ConversationId = conversationId,
            ClassId = classId,
            Kind = ChatConversationKind.Class.ToString(),
            Status = ChatConversationStatus.Open.ToString(),
            LastSequence = 4
        };
        SetupClass(classId, teacherUserId, teacher.TeacherProfile!.TeacherId);
        _repo.Setup(x => x.GetConversationForUpdateAsync(conversationId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(conversation);
        _repo.Setup(x => x.GetPeriodsForUserAsync(conversationId, teacherUserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                new ChatMembershipPeriod
                {
                    ConversationId = conversationId,
                    UserId = teacherUserId,
                    StartSequence = 1,
                    JoinedAt = _now
                }
            ]);
        return (teacher, conversation);
    }

    private void SetupClass(Guid classId, Guid teacherUserId, Guid teacherId)
    {
        _repo.Setup(x => x.GetClassContextAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ChatClassContext(
                classId,
                "Toán 9A",
                "Toán",
                ClassStatus.Active.ToString(),
                teacherId,
                teacherUserId,
                "Cô Lan"));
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

    private static ChatMessageLink LinkRow(Guid conversationId, Guid senderUserId, long sequence, string url)
    {
        var extracted = ChatHttpLinkExtractor.Extract(url).Single();
        var messageId = Guid.NewGuid();
        return new ChatMessageLink
        {
            MessageLinkId = Guid.NewGuid(),
            ConversationId = conversationId,
            MessageId = messageId,
            Url = extracted.Url,
            Host = extracted.Host,
            Title = extracted.Title,
            Message = new ChatMessage
            {
                MessageId = messageId,
                ConversationId = conversationId,
                Sequence = sequence,
                SenderUserId = senderUserId,
                SentAt = new DateTime(2026, 9, 16, 1, 0, 0, DateTimeKind.Utc),
                Kind = ChatMessageKind.User.ToString(),
                Text = url
            }
        };
    }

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

public sealed class ChatHttpLinkExtractorTests
{
    [Fact]
    public void Extract_TakesHttpUrlsStripsPunctuationAndCapsCount()
    {
        var links = ChatHttpLinkExtractor.Extract(
            "Xem https://example.com/a, http://tute.local/b và javascript:alert(1)");
        links.Should().HaveCount(2);
        links[0].Url.Should().Be("https://example.com/a");
        links[0].Host.Should().Be("example.com");
        links[0].Title.Should().Be("a");
        links[1].Url.Should().Be("http://tute.local/b");
    }

    [Fact]
    public void Extract_UsesHostWhenPathEmptyAndSkipsDuplicates()
    {
        var links = ChatHttpLinkExtractor.Extract("https://ok.example https://ok.example");
        links.Should().ContainSingle();
        links[0].Title.Should().Be("ok.example");
        ChatHttpLinkExtractor.Extract("javascript:alert(1)").Should().BeEmpty();
        ChatHttpLinkExtractor.Extract(null).Should().BeEmpty();
    }
}
