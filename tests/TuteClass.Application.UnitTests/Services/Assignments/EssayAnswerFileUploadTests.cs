using FluentAssertions;
using Microsoft.Extensions.Options;
using Moq;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.Assignments;
using TuteClass.Application.Services.Assignments.Models;
using TuteClass.Application.Services.Assignments.Models.AiContracts;
using TuteClass.Application.UnitTests.TestHelpers;
using TuteClass.Domain.Entities.Assignments;
using TuteClass.Domain.Entities.Messaging;
using TuteClass.Domain.Entities.Users;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.UnitTests.Services.Assignments;

public sealed class EssayAnswerFileUploadTests
{
    [Fact]
    public async Task OcrAttachment_RejectsAnotherStudentsAttempt()
    {
        var questionId = Guid.NewGuid();
        var attempt = CreateAttempt(questionId, "ESSAY");
        attempt.StudentId = Guid.NewGuid();
        _assignments.Setup(x => x.GetAttemptByIdAsync(attempt.AttemptId, true, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(attempt);
        await Assert.ThrowsAsync<ForbiddenException>(() =>
            _service.OcrEssayAnswerAttachmentAsync(attempt.AttemptId, questionId, Guid.NewGuid()));
    }

    [Fact]
    public async Task OcrAttachment_RejectsSubmittedAttempt()
    {
        var questionId = Guid.NewGuid();
        var attempt = CreateAttempt(questionId, "ESSAY");
        attempt.Status = AttemptStatuses.Submitted;
        _assignments.Setup(x => x.GetAttemptByIdAsync(attempt.AttemptId, true, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(attempt);
        await Assert.ThrowsAsync<BadRequestException>(() =>
            _service.OcrEssayAnswerAttachmentAsync(attempt.AttemptId, questionId, Guid.NewGuid()));
    }

    private readonly Guid _userId = Guid.NewGuid();
    private readonly Guid _studentId = Guid.NewGuid();
    private readonly Mock<IAssignmentRepository> _assignments = new();
    private readonly Mock<IObjectStorageService> _storage = new();
    private readonly Mock<IOutboxRepository> _outbox = new();
    private readonly Mock<IUnitOfWork> _unitOfWork = new();
    private readonly AssignmentService _service;

    public EssayAnswerFileUploadTests()
    {
        var currentUser = MockCurrentUser.CreateAuthenticated(_userId);
        var users = new Mock<IUserRepository>();
        users
            .Setup(repository => repository.GetStudentProfileByUserIdAsync(_userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new StudentProfile { StudentId = _studentId, UserId = _userId });
        _outbox
            .Setup(repository => repository.AddAsync(It.IsAny<OutboxMessage>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        _unitOfWork.Setup(work => work.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);
        _storage
            .Setup(storage => storage.UploadAsync(
                It.IsAny<Stream>(),
                "test-bucket",
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync((Stream _, string _, string key, string _, CancellationToken _) => key);
        _storage
            .Setup(storage => storage.GetPresignedUrlAsync(
                "test-bucket",
                It.IsAny<string>(),
                It.IsAny<TimeSpan>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync((string _, string key, TimeSpan _, CancellationToken _) => $"https://signed/{key}");
        _service = AssignmentServiceFactory.Create(
            currentUser.Object,
            users.Object,
            _assignments.Object,
            objectStorageService: _storage.Object,
            outboxRepository: _outbox.Object,
            unitOfWork: _unitOfWork.Object,
            storageOptions: Options.Create(new ObjectStorageOptions { BucketName = "test-bucket" }));
    }

    [Fact]
    public async Task UploadEssayFile_Docx_StoresAttachmentAndEnqueuesPreview()
    {
        var questionId = Guid.NewGuid();
        var attempt = CreateAttempt(questionId, "ESSAY");
        StudentAnswerAttachment? saved = null;
        _assignments
            .Setup(repository => repository.GetAttemptByIdAsync(attempt.AttemptId, true, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(attempt);
        _assignments
            .Setup(repository => repository.GetStudentAnswerAsync(attempt.AttemptId, questionId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((StudentAnswer?)null);
        _assignments
            .Setup(repository => repository.AddStudentAnswerAsync(It.IsAny<StudentAnswer>(), It.IsAny<CancellationToken>()))
            .Callback<StudentAnswer, CancellationToken>((answer, _) => attempt.StudentAnswers.Add(answer))
            .Returns(Task.CompletedTask);
        _assignments
            .Setup(repository => repository.AddStudentAnswerAttachmentAsync(It.IsAny<StudentAnswerAttachment>(), It.IsAny<CancellationToken>()))
            .Callback<StudentAnswerAttachment, CancellationToken>((attachment, _) => saved = attachment)
            .Returns(Task.CompletedTask);

        var bytes = new byte[] { 1, 2, 3, 4 };
        var result = await _service.UploadEssayAnswerFileAsync(
            attempt.AttemptId,
            questionId,
            new ExamImportFigureUploadInput(
                new MemoryStream(bytes),
                "bai.docx",
                "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
                bytes.Length));

        saved.Should().NotBeNull();
        saved!.OriginalName.Should().Be("bai.docx");
        saved.PreviewKey.Should().EndWith(".preview.pdf");
        result.PreviewUrl.Should().BeNull();
        result.Url.Should().StartWith("https://signed/");
        _storage.Verify(
            storage => storage.GetPresignedUrlAsync(
                "test-bucket",
                It.IsAny<string>(),
                It.Is<TimeSpan>(expiry => expiry > TimeSpan.Zero && expiry <= TimeSpan.FromHours(1)),
                It.IsAny<CancellationToken>()),
            Times.Once);
        _outbox.Verify(
            repository => repository.AddAsync(
                It.Is<OutboxMessage>(message => message.EventType == DocumentPreviewAiContract.EventType),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task UploadEssayFile_McqQuestion_Throws()
    {
        var questionId = Guid.NewGuid();
        var attempt = CreateAttempt(questionId, "MCQ");
        _assignments
            .Setup(repository => repository.GetAttemptByIdAsync(attempt.AttemptId, true, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(attempt);

        var act = () => _service.UploadEssayAnswerFileAsync(
            attempt.AttemptId,
            questionId,
            new ExamImportFigureUploadInput(new MemoryStream([1, 2, 3]), "a.png", "image/png", 3));

        var exception = await act.Should().ThrowAsync<BadRequestException>();
        exception.Which.Code.Should().Be("ESSAY_FILE_NOT_ALLOWED");
    }

    [Fact]
    public async Task DeleteEssayFile_SoftDeletesAttachment()
    {
        var questionId = Guid.NewGuid();
        var attempt = CreateAttempt(questionId, "ESSAY");
        var answer = new StudentAnswer
        {
            AnswerId = Guid.NewGuid(),
            AttemptId = attempt.AttemptId,
            QuestionId = questionId,
            CreatedAt = DateTime.UtcNow,
        };
        var attachment = new StudentAnswerAttachment
        {
            AttachmentId = Guid.NewGuid(),
            AnswerId = answer.AnswerId,
            FileName = "a.pdf",
            OriginalName = "a.pdf",
            ContentType = "application/pdf",
            ObjectKey = "attempts/a.pdf",
            SizeBytes = 3,
            CreatedAt = DateTime.UtcNow,
        };
        answer.Attachments.Add(attachment);
        attempt.StudentAnswers.Add(answer);
        _assignments
            .Setup(repository => repository.GetAttemptByIdAsync(attempt.AttemptId, true, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(attempt);
        _assignments
            .Setup(repository => repository.GetStudentAnswerAsync(attempt.AttemptId, questionId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(answer);

        await _service.DeleteEssayAnswerFileAsync(attempt.AttemptId, questionId, attachment.AttachmentId);

        attachment.IsDeleted.Should().BeTrue();
        attachment.DeletedAt.Should().BeNull("the mocked unit of work does not run the audit interceptor");
        attachment.DeletedByUserId.Should().Be(_userId);
        _unitOfWork.Verify(work => work.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    private AssignmentAttempt CreateAttempt(Guid questionId, string questionType)
    {
        var examId = Guid.NewGuid();
        return new AssignmentAttempt
        {
            AttemptId = Guid.NewGuid(),
            AssignmentId = examId,
            StudentId = _studentId,
            StartedAt = DateTime.UtcNow.AddMinutes(-5),
            ExpiresAt = DateTime.UtcNow.AddMinutes(40),
            Status = AttemptStatuses.InProgress,
            Assignment = new Assignment
            {
                AssignmentId = examId,
                Title = "Đề",
                DurationMinutes = 45,
                Questions =
                [
                    new AssignmentQuestion
                    {
                        QuestionId = questionId,
                        AssignmentId = examId,
                        QuestionType = questionType,
                        Content = "Câu",
                        Score = 5,
                        OrderIndex = 1,
                        Options = []
                    }
                ]
            },
            StudentAnswers = []
        };
    }
}
