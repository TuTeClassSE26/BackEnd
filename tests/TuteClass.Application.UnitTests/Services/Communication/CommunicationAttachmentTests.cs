using System.Text;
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

public sealed class CommunicationAttachmentTests
{
    private readonly Mock<ICommunicationRepository> _repo = new();
    private readonly Mock<IUserRepository> _users = new();
    private readonly Mock<IUnitOfWork> _unitOfWork = new();
    private readonly Mock<IDateTime> _dateTime = new();
    private readonly Mock<IChatRealtimePublisher> _realtime = new();
    private readonly Mock<IChatAttachmentStorage> _storage = new();
    private readonly DateTime _now = new(2026, 9, 16, 3, 0, 0, DateTimeKind.Utc);

    public CommunicationAttachmentTests()
    {
        _dateTime.Setup(x => x.UtcNow).Returns(_now);
        var transaction = new Mock<IApplicationTransaction>();
        transaction.Setup(x => x.CommitAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        transaction.Setup(x => x.RollbackAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        transaction.Setup(x => x.DisposeAsync()).Returns(ValueTask.CompletedTask);
        _unitOfWork.Setup(x => x.BeginTransactionAsync(It.IsAny<CancellationToken>())).ReturnsAsync(transaction.Object);
        _unitOfWork.Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);
        _storage.Setup(x => x.PutAsync(
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<Stream>(),
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        _storage.Setup(x => x.DeleteAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        _repo.Setup(x => x.ListUnattachedByUploaderAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        _repo.Setup(x => x.GetUserDirectoryAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, (string FullName, string RoleName)>());
        _repo.Setup(x => x.GetPeriodsAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
    }

    [Fact]
    public async Task Upload_ZipWithoutPk_ThrowsUnsupported()
    {
        var (teacher, conversation) = SetupSendableTeacher();
        await using var stream = new MemoryStream(Encoding.ASCII.GetBytes("not-a-zip"));

        var act = () => CreateSut(teacher).UploadAttachmentAsync(new UploadChatAttachmentInput(
            conversation.ConversationId,
            "notes.zip",
            "application/zip",
            stream,
            stream.Length));

        await act.Should().ThrowAsync<UnsupportedMediaTypeException>();
        _storage.Verify(
            x => x.PutAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Theory]
    [InlineData("malware.exe", new byte[] { 0x4D, 0x5A, 0x90, 0x00 })]
    [InlineData("archive.7z", new byte[] { 0x37, 0x7A, 0xBC, 0xAF, 0x27, 0x1C })]
    public async Task Upload_BlockedTypes_ThrowUnsupported(string fileName, byte[] content)
    {
        var (teacher, conversation) = SetupSendableTeacher();
        await using var stream = new MemoryStream(content);

        var act = () => CreateSut(teacher).UploadAttachmentAsync(new UploadChatAttachmentInput(
            conversation.ConversationId,
            fileName,
            "application/octet-stream",
            stream,
            stream.Length));

        await act.Should().ThrowAsync<UnsupportedMediaTypeException>();
    }

    [Fact]
    public async Task Upload_ZipWithPk_IsReady()
    {
        var (teacher, conversation) = SetupSendableTeacher();
        var bytes = Encoding.ASCII.GetBytes("PK\u0003\u0004hello");
        await using var stream = new MemoryStream(bytes);
        ChatAttachment? saved = null;
        _repo.Setup(x => x.AddAttachmentAsync(It.IsAny<ChatAttachment>(), It.IsAny<CancellationToken>()))
            .Callback<ChatAttachment, CancellationToken>((attachment, _) => saved = attachment)
            .Returns(Task.CompletedTask);

        var result = await CreateSut(teacher).UploadAttachmentAsync(new UploadChatAttachmentInput(
            conversation.ConversationId,
            "notes.zip",
            "application/zip",
            stream,
            bytes.Length));

        result.Status.Should().Be(ChatAttachmentStatus.Ready);
        result.MediaKind.Should().Be(ChatMediaKind.Archive);
        saved.Should().NotBeNull();
        saved!.ObjectKey.Should().Contain("/original.zip");
        _storage.Verify(x => x.PutAsync(
            "chat-bucket",
            It.Is<string>(key => key.StartsWith("chat/", StringComparison.Ordinal)),
            It.IsAny<Stream>(),
            "application/zip",
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Upload_RarMagic_IsReady()
    {
        var (teacher, conversation) = SetupSendableTeacher();
        var bytes = Encoding.ASCII.GetBytes("Rar!\u001a\u0007\u0000data");
        await using var stream = new MemoryStream(bytes);
        _repo.Setup(x => x.AddAttachmentAsync(It.IsAny<ChatAttachment>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        var result = await CreateSut(teacher).UploadAttachmentAsync(new UploadChatAttachmentInput(
            conversation.ConversationId,
            "pack.rar",
            "application/vnd.rar",
            stream,
            bytes.Length));

        result.Status.Should().Be(ChatAttachmentStatus.Ready);
        result.MediaKind.Should().Be(ChatMediaKind.Archive);
    }

    [Fact]
    public async Task SendMessage_EmptyTextWithoutAttachments_ThrowsValidation()
    {
        var (teacher, conversation) = SetupSendableTeacher();
        var act = () => CreateSut(teacher).SendMessageAsync(
            new SendChatMessageInput(conversation.ConversationId, Guid.NewGuid(), "   "));
        await act.Should().ThrowAsync<TuteClass.Application.Common.Exceptions.ValidationException>();
        _repo.Verify(x => x.AddMessageAsync(It.IsAny<ChatMessage>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task SendMessage_AttachmentIds_AttachesOnce()
    {
        var (teacher, conversation) = SetupSendableTeacher();
        var attachmentId = Guid.NewGuid();
        var attachment = ReadyAttachment(attachmentId, conversation.ConversationId, teacher.UserId);
        _repo.Setup(x => x.GetConversationForUpdateAsync(conversation.ConversationId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(conversation);
        _repo.Setup(x => x.GetMessageByClientIdAsync(
                conversation.ConversationId, teacher.UserId, It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((ChatMessage?)null);
        _repo.Setup(x => x.GetAttachmentsByIdsForUpdateAsync(
                It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([attachment]);
        _repo.Setup(x => x.AddMessageAsync(It.IsAny<ChatMessage>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        _repo.Setup(x => x.AddOutboxAsync(It.IsAny<ChatOutbox>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        _repo.Setup(x => x.GetUserDirectoryAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, (string FullName, string RoleName)>
            {
                [teacher.UserId] = (teacher.FullName, RoleNames.Teacher)
            });

        var result = await CreateSut(teacher).SendMessageAsync(
            new SendChatMessageInput(conversation.ConversationId, Guid.NewGuid(), string.Empty, [attachmentId]));

        result.Attachments.Should().ContainSingle(item => item.AttachmentId == attachmentId);
        attachment.Status.Should().Be(ChatAttachmentStatus.Attached);
        attachment.MessageId.Should().Be(result.MessageId);
        attachment.ExpiresAt.Should().BeNull();

        var second = () => CreateSut(teacher).SendMessageAsync(
            new SendChatMessageInput(conversation.ConversationId, Guid.NewGuid(), "lần hai", [attachmentId]));
        await second.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task OpenContent_OtherConversation_ThrowsNotFound()
    {
        var teacherUserId = Guid.NewGuid();
        var outsider = CreateStudentUser(Guid.NewGuid());
        var classId = Guid.NewGuid();
        var conversationId = Guid.NewGuid();
        var otherConversationId = Guid.NewGuid();
        var attachment = new ChatAttachment
        {
            AttachmentId = Guid.NewGuid(),
            ConversationId = conversationId,
            UploadedByUserId = teacherUserId,
            MessageId = Guid.NewGuid(),
            Status = ChatAttachmentStatus.Attached,
            BucketName = "chat-bucket",
            ObjectKey = "chat/a/b/original.zip",
            OriginalFileName = "notes.zip",
            ContentType = "application/zip",
            MediaKind = ChatMediaKind.Archive,
            SizeBytes = 12,
            Message = new ChatMessage
            {
                MessageId = Guid.NewGuid(),
                ConversationId = conversationId,
                Sequence = 2,
                SenderUserId = teacherUserId
            }
        };

        SetupClass(classId, teacherUserId, Guid.NewGuid());
        _repo.Setup(x => x.GetAttachmentByIdAsync(attachment.AttachmentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(attachment);
        _repo.Setup(x => x.GetConversationByIdAsync(conversationId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ChatConversation
            {
                ConversationId = conversationId,
                ClassId = classId,
                Kind = ChatConversationKind.Direct.ToString(),
                TeacherUserId = teacherUserId,
                StudentUserId = Guid.NewGuid(),
                Status = ChatConversationStatus.Open.ToString()
            });
        _repo.Setup(x => x.GetPeriodsForUserAsync(conversationId, outsider.UserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        _ = otherConversationId;

        var act = () => CreateSut(outsider).OpenAttachmentContentAsync(attachment.AttachmentId, null, null);
        await act.Should().ThrowAsync<NotFoundException>();
        _storage.Verify(
            x => x.OpenReadAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<long?>(), It.IsAny<long?>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task Cleanup_DoesNotExpireAttached()
    {
        var attached = new ChatAttachment
        {
            AttachmentId = Guid.NewGuid(),
            Status = ChatAttachmentStatus.Attached,
            MessageId = Guid.NewGuid(),
            BucketName = "chat-bucket",
            ObjectKey = "chat/a/b/original.zip",
            ExpiresAt = _now.AddHours(-1)
        };
        var expiredReady = new ChatAttachment
        {
            AttachmentId = Guid.NewGuid(),
            Status = ChatAttachmentStatus.Ready,
            MessageId = null,
            BucketName = "chat-bucket",
            ObjectKey = "chat/a/c/original.zip",
            ExpiresAt = _now.AddHours(-1)
        };
        _repo.Setup(x => x.ListExpiredUnattachedAsync(_now, 50, It.IsAny<CancellationToken>()))
            .ReturnsAsync([expiredReady]);

        await CreateSut(CreateTeacherUser(Guid.NewGuid())).CleanupExpiredChatAttachmentsAsync();

        expiredReady.Status.Should().Be(ChatAttachmentStatus.Expired);
        attached.Status.Should().Be(ChatAttachmentStatus.Attached);
        _storage.Verify(x => x.DeleteAsync("chat-bucket", expiredReady.ObjectKey, It.IsAny<CancellationToken>()), Times.Once);
        _storage.Verify(x => x.DeleteAsync("chat-bucket", attached.ObjectKey, It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ListAttachments_ReturnsAttachedImagesNewestFirst()
    {
        var (teacher, conversation) = SetupSendableTeacher();
        var older = AttachedImage(conversation.ConversationId, teacher.UserId, 3, "old.jpg");
        var newer = AttachedImage(conversation.ConversationId, teacher.UserId, 8, "new.jpg");
        _repo.Setup(x => x.GetPeriodsAsync(conversation.ConversationId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        _repo.Setup(x => x.ListAttachedAsync(
                conversation.ConversationId,
                It.Is<IReadOnlyCollection<string>>(kinds => kinds.Contains(ChatMediaKind.Image)),
                null,
                40,
                It.IsAny<Guid>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync([newer, older]);
        _repo.Setup(x => x.GetUserDirectoryAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, (string FullName, string RoleName)>
            {
                [teacher.UserId] = ("Cô Lan", RoleNames.Teacher)
            });

        var result = await CreateSut(teacher).ListAttachmentsAsync(
            new ListChatAttachmentsInput(conversation.ConversationId, "Image", null, null));

        result.Items.Should().HaveCount(2);
        result.Items[0].OriginalFileName.Should().Be("new.jpg");
        result.Items[0].SenderDisplayName.Should().Be("Cô Lan");
        result.Items[0].Sequence.Should().Be(8);
        result.HasMore.Should().BeFalse();
    }

    [Fact]
    public async Task ListAttachments_StudentHidesMessagesOutsidePeriod()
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
        _repo.Setup(x => x.GetPeriodsAsync(conversationId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        var hidden = AttachedImage(conversationId, teacherUserId, 4, "old.png");
        var visible = AttachedImage(conversationId, teacherUserId, 12, "new.png");
        _repo.Setup(x => x.ListAttachedAsync(
                conversationId,
                It.IsAny<IReadOnlyCollection<string>>(),
                null,
                40,
                It.IsAny<Guid>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync([visible, hidden]);
        _repo.Setup(x => x.GetUserDirectoryAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, (string FullName, string RoleName)>
            {
                [teacherUserId] = ("Cô Lan", RoleNames.Teacher)
            });

        var result = await CreateSut(student).ListAttachmentsAsync(
            new ListChatAttachmentsInput(conversationId, "Image", null, null));

        result.Items.Should().ContainSingle(item => item.OriginalFileName == "new.png");
        result.Items.Should().NotContain(item => item.OriginalFileName == "old.png");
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
        _repo.Setup(x => x.GetConversationByIdAsync(conversationId, It.IsAny<CancellationToken>()))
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
            _storage.Object,
            new ChatFileInspector(),
            Options.Create(new ChatStorageOptions
            {
                BucketName = "chat-bucket",
                Region = "ap-southeast-1",
                KeyPrefix = "chat/",
                TemporaryUploadTtlHours = 24
            }),
            new ListChatMessagesInputValidator(),
            new SendChatMessageInputValidator(),
            new UpdateChatReadStateInputValidator(),
            new ListChatAttachmentsInputValidator(),
            new ListChatLinksInputValidator(),
            Mock.Of<ILogger<CommunicationService>>(),
            Mock.Of<INotificationOutboxWriter>());
    }

    private static ChatAttachment ReadyAttachment(Guid attachmentId, Guid conversationId, Guid uploaderUserId)
        => new()
        {
            AttachmentId = attachmentId,
            ConversationId = conversationId,
            UploadedByUserId = uploaderUserId,
            Status = ChatAttachmentStatus.Ready,
            MessageId = null,
            OriginalFileName = "notes.zip",
            MediaKind = ChatMediaKind.Archive,
            ContentType = "application/zip",
            SizeBytes = 12,
            BucketName = "chat-bucket",
            ObjectKey = $"chat/{conversationId:D}/{attachmentId:D}/original.zip",
            ExpiresAt = DateTime.UtcNow.AddHours(24)
        };

    private static ChatAttachment AttachedImage(Guid conversationId, Guid senderUserId, long sequence, string fileName)
    {
        var messageId = Guid.NewGuid();
        return new ChatAttachment
        {
            AttachmentId = Guid.NewGuid(),
            ConversationId = conversationId,
            UploadedByUserId = senderUserId,
            MessageId = messageId,
            Status = ChatAttachmentStatus.Attached,
            OriginalFileName = fileName,
            MediaKind = ChatMediaKind.Image,
            ContentType = "image/jpeg",
            SizeBytes = 1200,
            Message = new ChatMessage
            {
                MessageId = messageId,
                ConversationId = conversationId,
                Sequence = sequence,
                SenderUserId = senderUserId,
                SentAt = new DateTime(2026, 9, 16, 1, 0, 0, DateTimeKind.Utc),
                Kind = ChatMessageKind.User.ToString()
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
