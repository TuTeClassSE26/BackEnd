using FluentAssertions;
using Microsoft.Extensions.Options;
using Moq;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.Assignments;
using TuteClass.Application.Services.Assignments.Models;
using TuteClass.Application.UnitTests.TestHelpers;
using TuteClass.Domain.Entities.Assignments;
using TuteClass.Domain.Entities.Classes;
using TuteClass.Domain.Entities.Users;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.UnitTests.Services.Assignments;

public sealed class TeacherAnnotationTests
{
    private readonly Guid _userId = Guid.NewGuid();
    private readonly Guid _teacherId = Guid.NewGuid();
    private readonly Guid _classId = Guid.NewGuid();
    private readonly Guid _assignmentId = Guid.NewGuid();
    private readonly Guid _attemptId = Guid.NewGuid();
    private readonly Guid _essayId = Guid.NewGuid();
    private readonly Guid _attachmentId = Guid.NewGuid();
    private readonly Mock<IAssignmentRepository> _assignments = new();
    private readonly Mock<IUnitOfWork> _unitOfWork = new();
    private readonly AssignmentService _service;

    public TeacherAnnotationTests()
    {
        var currentUser = MockCurrentUser.CreateAuthenticated(_userId);
        var users = new Mock<IUserRepository>();
        users
            .Setup(repository => repository.GetTeacherProfileByUserIdAsync(_userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TeacherProfile { TeacherId = _teacherId, UserId = _userId });
        _unitOfWork.Setup(work => work.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);
        _service = AssignmentServiceFactory.Create(
            currentUser.Object,
            users.Object,
            _assignments.Object,
            unitOfWork: _unitOfWork.Object,
            storageOptions: Options.Create(new ObjectStorageOptions { BucketName = "test-bucket" }));
    }

    [Fact]
    public async Task GetAttemptAnnotations_WhenMissing_ReturnsRevisionZero()
    {
        _assignments
            .Setup(repository => repository.GetAttemptByIdAsync(_attemptId, true, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(CreateAttempt());
        _assignments
            .Setup(repository => repository.GetAttemptAnswerAnnotationAsync(_attemptId, _essayId, _attachmentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((AttemptAnswerAnnotation?)null);

        var result = await _service.GetAttemptAnnotationsAsync(_assignmentId, _attemptId, _essayId, _attachmentId);

        result.Revision.Should().Be(0);
        result.Layers.Should().BeEmpty();
    }

    [Fact]
    public async Task SaveAttemptAnnotations_StaleRevision_ThrowsConflict()
    {
        _assignments
            .Setup(repository => repository.GetAttemptByIdAsync(_attemptId, true, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(CreateAttempt());
        _assignments
            .Setup(repository => repository.GetAttemptAnswerAnnotationAsync(_attemptId, _essayId, _attachmentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AttemptAnswerAnnotation
            {
                AttemptId = _attemptId,
                QuestionId = _essayId,
                AttachmentId = _attachmentId,
                Revision = 2,
                PayloadJson = "{\"layers\":[]}"
            });

        var act = () => _service.SaveAttemptAnnotationsAsync(
            _assignmentId,
            _attemptId,
            _essayId,
            _attachmentId,
            new SaveAttemptAnnotationsInput(0, []));

        await act.Should().ThrowAsync<ConflictException>().Where(exception => exception.Code == "ANNOTATION_CONFLICT");
    }

    [Fact]
    public async Task GetAttemptAttachmentFile_DownloadsObjectKeyWhenPreviewMissing()
    {
        var storage = new Mock<IObjectStorageService>();
        var payload = new byte[] { 37, 80, 68, 70 };
        storage
            .Setup(service => service.DownloadAsync("test-bucket", "attempts/a/bai.docx", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MemoryStream(payload));
        var service = CreateService(storage.Object);
        _assignments
            .Setup(repository => repository.GetAttemptByIdAsync(_attemptId, true, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(CreateAttempt());

        var result = await service.GetAttemptAttachmentFileAsync(_assignmentId, _attemptId, _essayId, _attachmentId);

        result.FileName.Should().Be("bai.docx");
        result.ContentType.Should().Contain("wordprocessingml");
        using var buffer = new MemoryStream();
        await result.Content.CopyToAsync(buffer);
        buffer.ToArray().Should().Equal(payload);
    }

    [Fact]
    public async Task GetAttemptAttachmentFile_WhenObjectMissing_ThrowsNotFound()
    {
        var storage = new Mock<IObjectStorageService>();
        storage
            .Setup(service => service.DownloadAsync("test-bucket", "attempts/a/bai.docx", It.IsAny<CancellationToken>()))
            .ReturnsAsync((Stream?)null);
        var service = CreateService(storage.Object);
        _assignments
            .Setup(repository => repository.GetAttemptByIdAsync(_attemptId, true, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(CreateAttempt());

        var act = () => service.GetAttemptAttachmentFileAsync(_assignmentId, _attemptId, _essayId, _attachmentId);

        await act.Should().ThrowAsync<NotFoundException>().WithMessage("*storage*");
    }

    private AssignmentService CreateService(IObjectStorageService storage)
        => AssignmentServiceFactory.Create(
            MockCurrentUser.CreateAuthenticated(_userId).Object,
            CreateUsers().Object,
            _assignments.Object,
            unitOfWork: _unitOfWork.Object,
            objectStorageService: storage,
            storageOptions: Options.Create(new ObjectStorageOptions { BucketName = "test-bucket" }));

    private Mock<IUserRepository> CreateUsers()
    {
        var users = new Mock<IUserRepository>();
        users
            .Setup(repository => repository.GetTeacherProfileByUserIdAsync(_userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TeacherProfile { TeacherId = _teacherId, UserId = _userId });
        return users;
    }

    private AssignmentAttempt CreateAttempt()
    {
        var assignment = new Assignment
        {
            AssignmentId = _assignmentId,
            ClassId = _classId,
            Class = new ClassEntity { ClassId = _classId, TeacherId = _teacherId, ClassName = "Toán 9A" },
            Questions =
            [
                new AssignmentQuestion { QuestionId = _essayId, QuestionType = "ESSAY", Score = 6, Content = "Essay" }
            ]
        };
        var attempt = new AssignmentAttempt
        {
            AttemptId = _attemptId,
            AssignmentId = _assignmentId,
            Status = AttemptStatuses.Submitted,
            Assignment = assignment,
            StudentAnswers =
            [
                new StudentAnswer
                {
                    QuestionId = _essayId,
                    Attachments =
                    [
                        new StudentAnswerAttachment
                        {
                            AttachmentId = _attachmentId,
                            OriginalName = "bai.docx",
                            FileName = "bai.docx",
                            ContentType = "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
                            ObjectKey = "attempts/a/bai.docx"
                        }
                    ]
                }
            ]
        };
        assignment.Attempts = [attempt];
        return attempt;
    }
}
