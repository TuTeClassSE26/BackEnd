using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.Assignments;
using TuteClass.Application.Services.Assignments.Helpers;
using TuteClass.Application.Services.Assignments.Models;
using TuteClass.Application.Services.Assignments.Validators;
using TuteClass.Application.UnitTests.TestHelpers;
using TuteClass.Domain.Entities.Classes;
using TuteClass.Domain.Entities.Messaging;
using TuteClass.Domain.Entities.Schedules;
using TuteClass.Domain.Entities.Subjects;
using TuteClass.Domain.Entities.Users;
using TuteClass.Domain.Enums;
using TuteClass.Domain.Entities.Assignments;

namespace TuteClass.Application.UnitTests.Services.Assignments;

public sealed class ExamImportServiceTests
{
    private readonly Mock<ICurrentUser> _currentUserMock = new();
    private readonly Mock<IUserRepository> _userRepositoryMock = new();
    private readonly Mock<ISubjectRepository> _subjectRepositoryMock = new();
    private readonly Mock<IScheduleRepository> _scheduleRepositoryMock = new();
    private readonly Mock<IClassRepository> _classRepositoryMock = new();
    private readonly Mock<IExamImportJobRepository> _examImportJobRepositoryMock = new();
    private readonly Mock<IOutboxRepository> _outboxRepositoryMock = new();
    private readonly Mock<IUnitOfWork> _unitOfWorkMock = new();
    private readonly Mock<IApplicationTransaction> _transactionMock = new();
    private readonly Mock<IExamImportFileValidator> _fileValidatorMock = new();
    private readonly Mock<IObjectStorageService> _objectStorageServiceMock = new();
    private readonly IOptions<ObjectStorageOptions> _storageOptions = Options.Create(new ObjectStorageOptions
    {
        BucketName = "test-exam-bucket",
        Region = "ap-southeast-1"
    });
    private readonly Mock<ILogger<AssignmentService>> _loggerMock = new();
    private readonly Mock<TuteClass.Application.Services.Subscriptions.ISubscriptionService> _subscriptions = new();

    private readonly AssignmentService _service;

    public ExamImportServiceTests()
    {
        _unitOfWorkMock
            .Setup(u => u.BeginTransactionAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(_transactionMock.Object);

        _unitOfWorkMock
            .Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(1);

        _service = AssignmentServiceFactory.Create(
            _currentUserMock.Object,
            _userRepositoryMock.Object,
            Mock.Of<IAssignmentRepository>(),
            classRepository: _classRepositoryMock.Object,
            scheduleRepository: _scheduleRepositoryMock.Object,
            examImportJobRepository: _examImportJobRepositoryMock.Object,
            subjectRepository: _subjectRepositoryMock.Object,
            outboxRepository: _outboxRepositoryMock.Object,
            fileValidator: _fileValidatorMock.Object,
            unitOfWork: _unitOfWorkMock.Object,
            objectStorageService: _objectStorageServiceMock.Object,
            storageOptions: _storageOptions,
            logger: _loggerMock.Object,
            subscriptionService: _subscriptions.Object);
    }

    [Fact]
    public async Task UploadExamImport_FreeTeacher_IsRejectedBeforeStorageOrJobCreation()
    {
        var userId = Guid.NewGuid(); var teacherId = Guid.NewGuid();
        SetupAuthenticatedTeacher(userId, teacherId);
        _subscriptions.Setup(x => x.RequireAiAsync(teacherId, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ForbiddenException("Paid subscription required"));
        using var stream = new MemoryStream("%PDF-"u8.ToArray());
        var input = new UploadExamImportInput(stream, "exam.pdf", "application/pdf", stream.Length,
            "Exam", Guid.NewGuid(), "Grade10", Guid.NewGuid());
        await FluentActions.Invoking(() => _service.UploadExamImportAsync(input)).Should().ThrowAsync<ForbiddenException>();
        _objectStorageServiceMock.VerifyNoOtherCalls();
        _examImportJobRepositoryMock.VerifyNoOtherCalls();
        _outboxRepositoryMock.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task UploadExamImport_ValidRequest_UploadsToStorageAndUpdatesJob()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var subjectId = Guid.NewGuid();
        var sessionId = Guid.NewGuid();
        var gradeLevel = ClassGradeLevels.Grade10;

        SetupAuthenticatedTeacher(userId, teacherId);
        SetupSubject(subjectId, isDeleted: false);
        SetupSession(sessionId, teacherId, subjectId, gradeLevel, isDeleted: false);

        ExamImportJob? savedJob = null;
        _examImportJobRepositoryMock
            .Setup(x => x.AddAsync(It.IsAny<ExamImportJob>(), It.IsAny<CancellationToken>()))
            .Callback<ExamImportJob, CancellationToken>((job, _) => savedJob = job)
            .Returns(Task.CompletedTask);

        _examImportJobRepositoryMock
            .Setup(x => x.Update(It.IsAny<ExamImportJob>()));

        OutboxMessage? savedOutbox = null;
        _outboxRepositoryMock
            .Setup(x => x.AddAsync(It.IsAny<OutboxMessage>(), It.IsAny<CancellationToken>()))
            .Callback<OutboxMessage, CancellationToken>((msg, _) => savedOutbox = msg)
            .Returns(Task.CompletedTask);

        _objectStorageServiceMock
            .Setup(x => x.UploadAsync(
                It.IsAny<Stream>(),
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync("imports/key");

        using var stream = new MemoryStream("%PDF-"u8.ToArray());
        var input = new UploadExamImportInput(
            stream,
            "midterm_exam.pdf",
            "application/pdf",
            stream.Length,
            "Đề thi giữa kỳ Toán 10",
            subjectId,
            gradeLevel,
            sessionId,
            Guid.NewGuid());

        // Act
        var result = await _service.UploadExamImportAsync(input);

        // Assert
        result.Should().NotBeNull();
        result.JobId.Should().NotBeEmpty();
        result.ExamName.Should().Be("Đề thi giữa kỳ Toán 10");
        result.SubjectId.Should().Be(subjectId);
        result.GradeId.Should().Be(gradeLevel);
        result.SessionId.Should().Be(sessionId);
        result.FileName.Should().Be("midterm_exam.pdf");
        result.FileSizeBytes.Should().Be(stream.Length);
        result.ContentType.Should().Be("application/pdf");
        result.Status.Should().Be("QUEUED");
        result.Progress.Should().Be(10);
        result.OriginalBucket.Should().Be("test-exam-bucket");
        result.OriginalKey.Should().Be($"imports/{result.JobId}/original/source.pdf");

        _fileValidatorMock.Verify(
            x => x.Validate(stream, "midterm_exam.pdf", "application/pdf", stream.Length),
            Times.Once);

        _objectStorageServiceMock.Verify(
            x => x.UploadAsync(
                stream,
                "test-exam-bucket",
                $"imports/{result.JobId}/original/source.pdf",
                "application/pdf",
                It.IsAny<CancellationToken>()),
            Times.Once);

        savedJob.Should().NotBeNull();
        savedJob!.TeacherId.Should().Be(teacherId);
        savedJob.ExamName.Should().Be("Đề thi giữa kỳ Toán 10");
        savedJob.SubjectId.Should().Be(subjectId);
        savedJob.GradeId.Should().Be(gradeLevel);
        savedJob.SessionId.Should().Be(sessionId);
        savedJob.OriginalFileName.Should().Be("midterm_exam.pdf");
        savedJob.Status.Should().Be(ExamImportStatus.Queued);
        savedJob.Progress.Should().Be(10);
        savedJob.OriginalBucket.Should().Be("test-exam-bucket");
        savedJob.OriginalKey.Should().Be($"imports/{result.JobId}/original/source.pdf");
        savedJob.ErrorCode.Should().BeNull();
        savedJob.ErrorMessage.Should().BeNull();

        savedOutbox.Should().NotBeNull();
        savedOutbox!.AggregateId.Should().Be(result.JobId.ToString());
        savedOutbox.EventType.Should().Be("ExamImportRequested");
        savedOutbox.Status.Should().Be(OutboxMessageStatus.Pending);
        savedOutbox.Payload.Should().Contain(result.JobId.ToString());
        savedOutbox.Payload.Should().Contain("test-exam-bucket");
        using (var payload = JsonDocument.Parse(savedOutbox.Payload))
        {
            payload.RootElement.GetProperty("messageId").GetGuid().Should().Be(savedOutbox.Id);
            payload.RootElement.GetProperty("correlationId").GetString().Should().Be(result.JobId.ToString());
            payload.RootElement.GetProperty("documentId").GetGuid().Should().Be(savedJob.DocumentId);
        }

        _unitOfWorkMock.Verify(
            u => u.SaveChangesAsync(It.IsAny<CancellationToken>()),
            Times.Exactly(2));
        _examImportJobRepositoryMock.Verify(
            x => x.Update(It.Is<ExamImportJob>(job =>
                job.Status == ExamImportStatus.Queued &&
                job.OriginalKey == $"imports/{result.JobId}/original/source.pdf")),
            Times.Once);
        _outboxRepositoryMock.Verify(
            x => x.AddAsync(savedOutbox!, It.IsAny<CancellationToken>()),
            Times.Once);
        _transactionMock.Verify(t => t.CommitAsync(It.IsAny<CancellationToken>()), Times.Once);
        _transactionMock.Verify(t => t.RollbackAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task UploadExamImport_ValidDocxFile_UploadsWithDocxContentTypeAndKey()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var subjectId = Guid.NewGuid();
        var sessionId = Guid.NewGuid();
        var gradeLevel = ClassGradeLevels.Grade10;

        SetupAuthenticatedTeacher(userId, teacherId);
        SetupSubject(subjectId, isDeleted: false);
        SetupSession(sessionId, teacherId, subjectId, gradeLevel, isDeleted: false);

        ExamImportJob? savedJob = null;
        _examImportJobRepositoryMock
            .Setup(x => x.AddAsync(It.IsAny<ExamImportJob>(), It.IsAny<CancellationToken>()))
            .Callback<ExamImportJob, CancellationToken>((job, _) => savedJob = job)
            .Returns(Task.CompletedTask);

        _examImportJobRepositoryMock
            .Setup(x => x.Update(It.IsAny<ExamImportJob>()));

        using var stream = new MemoryStream("PK\x03\x04"u8.ToArray());
        var input = new UploadExamImportInput(
            stream,
            "MidtermDoc.DOCX",
            "application/octet-stream",
            stream.Length,
            "Đề thi giữa kỳ Toán 10",
            subjectId,
            gradeLevel,
            sessionId,
            Guid.NewGuid());

        // Act
        var result = await _service.UploadExamImportAsync(input);

        // Assert
        result.ContentType.Should().Be("application/vnd.openxmlformats-officedocument.wordprocessingml.document");
        result.OriginalKey.Should().Be($"imports/{result.JobId}/original/source.docx");

        _objectStorageServiceMock.Verify(
            x => x.UploadAsync(
                stream,
                "test-exam-bucket",
                $"imports/{result.JobId}/original/source.docx",
                "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task UploadExamImport_StorageUploadFails_PersistsOnlySafeErrorAndThrowsSafeException()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var subjectId = Guid.NewGuid();
        var sessionId = Guid.NewGuid();
        var gradeLevel = ClassGradeLevels.Grade10;

        SetupAuthenticatedTeacher(userId, teacherId);
        SetupSubject(subjectId, isDeleted: false);
        SetupSession(sessionId, teacherId, subjectId, gradeLevel, isDeleted: false);

        ExamImportJob? savedJob = null;
        _examImportJobRepositoryMock
            .Setup(x => x.AddAsync(It.IsAny<ExamImportJob>(), It.IsAny<CancellationToken>()))
            .Callback<ExamImportJob, CancellationToken>((job, _) => savedJob = job)
            .Returns(Task.CompletedTask);

        _examImportJobRepositoryMock
            .Setup(x => x.GetByIdAsync(It.IsAny<Guid>(), false, CancellationToken.None))
            .ReturnsAsync(() => savedJob);

        _objectStorageServiceMock
            .Setup(x => x.UploadAsync(
                It.IsAny<Stream>(),
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException(
                "Connection timeout to https://internal-s3:9000?token=do-not-expose"));
        _objectStorageServiceMock
            .Setup(x => x.DeleteAsync(
                It.IsAny<string>(),
                It.IsAny<string>(),
                CancellationToken.None))
            .ThrowsAsync(new InvalidOperationException("cleanup token=do-not-expose"));

        using var stream = new MemoryStream("%PDF-"u8.ToArray());
        var input = new UploadExamImportInput(
            stream,
            "exam.pdf",
            "application/pdf",
            stream.Length,
            "Đề thi",
            subjectId,
            gradeLevel,
            sessionId,
            Guid.NewGuid());

        // Act
        var act = () => _service.UploadExamImportAsync(input);

        // Assert
        await act.Should().ThrowAsync<ServiceUnavailableException>()
            .WithMessage(ExamImportErrorSanitizer.StorageFailureMessage);

        savedJob.Should().NotBeNull();
        savedJob!.Status.Should().Be(ExamImportStatus.Failed);
        savedJob.ErrorCode.Should().Be(ExamImportErrorSanitizer.StorageFailureCode);
        savedJob.ErrorMessage.Should().Be(ExamImportErrorSanitizer.StorageFailureMessage);
        savedJob.ErrorMessage.Should().NotContain("internal-s3");
        savedJob.ErrorMessage.Should().NotContain("token");
        savedJob.CompletedAt.Should().NotBeNull();
        savedJob.OriginalBucket.Should().Be("test-exam-bucket");
        savedJob.OriginalKey.Should().Be($"imports/{savedJob.JobId}/original/source.pdf");

        _examImportJobRepositoryMock.Verify(
            x => x.Update(It.Is<ExamImportJob>(j =>
                j.Status == ExamImportStatus.Failed &&
                j.ErrorMessage == ExamImportErrorSanitizer.StorageFailureMessage)),
            Times.Once);
        _outboxRepositoryMock.Verify(
            x => x.AddAsync(It.IsAny<OutboxMessage>(), It.IsAny<CancellationToken>()),
            Times.Never);
        _objectStorageServiceMock.Verify(
            x => x.DeleteAsync(
                "test-exam-bucket",
                $"imports/{savedJob.JobId}/original/source.pdf",
                CancellationToken.None),
            Times.Once);
    }

    [Fact]
    public async Task UploadExamImport_UnauthenticatedUser_ThrowsUnauthorizedException()
    {
        _currentUserMock.Setup(x => x.IsAuthenticated).Returns(false);
        _currentUserMock.Setup(x => x.UserId).Returns((Guid?)null);

        using var stream = new MemoryStream();
        var input = CreateDefaultInput(stream);

        var act = () => _service.UploadExamImportAsync(input);

        await act.Should().ThrowAsync<UnauthorizedException>();
    }

    [Fact]
    public async Task UploadExamImport_NonTeacherRole_ThrowsForbiddenException()
    {
        var userId = Guid.NewGuid();
        _currentUserMock.Setup(x => x.IsAuthenticated).Returns(true);
        _currentUserMock.Setup(x => x.UserId).Returns(userId);

        _userRepositoryMock
            .Setup(x => x.GetTeacherProfileByUserIdAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((TeacherProfile?)null);

        var studentUser = new User
        {
            UserId = userId,
            Role = new Role { RoleId = RoleNames.StudentRoleId, RoleName = RoleNames.Student }
        };
        _userRepositoryMock
            .Setup(x => x.GetByIdWithProfilesAsync(userId, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(studentUser);

        using var stream = new MemoryStream();
        var input = CreateDefaultInput(stream);

        var act = () => _service.UploadExamImportAsync(input);

        var ex = await act.Should().ThrowAsync<ForbiddenException>();
        ex.Which.Message.Should().Contain("Chỉ giáo viên");
    }

    [Fact]
    public async Task UploadExamImport_TeacherWithoutProfile_ThrowsForbiddenException()
    {
        var userId = Guid.NewGuid();
        _currentUserMock.Setup(x => x.IsAuthenticated).Returns(true);
        _currentUserMock.Setup(x => x.UserId).Returns(userId);

        _userRepositoryMock
            .Setup(x => x.GetTeacherProfileByUserIdAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((TeacherProfile?)null);

        var teacherUser = new User
        {
            UserId = userId,
            Role = new Role { RoleId = RoleNames.TeacherRoleId, RoleName = RoleNames.Teacher },
            TeacherProfile = null
        };
        _userRepositoryMock
            .Setup(x => x.GetByIdWithProfilesAsync(userId, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(teacherUser);

        using var stream = new MemoryStream();
        var input = CreateDefaultInput(stream);

        var act = () => _service.UploadExamImportAsync(input);

        await act.Should().ThrowAsync<ForbiddenException>();
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task UploadExamImport_EmptyExamName_ThrowsValidationForExamName(string examName)
    {
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        SetupAuthenticatedTeacher(userId, teacherId);

        using var stream = new MemoryStream();
        var input = new UploadExamImportInput(
            stream, "sample.pdf", "application/pdf", 100,
            examName, Guid.NewGuid(), "Grade10", Guid.NewGuid());

        var act = () => _service.UploadExamImportAsync(input);

        var ex = await act.Should().ThrowAsync<ValidationException>();
        ex.Which.Errors.Should().ContainKey("ExamName");
    }

    [Fact]
    public async Task UploadExamImport_EmptySubjectId_ThrowsValidationForSubject()
    {
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        SetupAuthenticatedTeacher(userId, teacherId);

        using var stream = new MemoryStream();
        var input = new UploadExamImportInput(
            stream, "sample.pdf", "application/pdf", 100,
            "Math Exam", Guid.Empty, "Grade10", Guid.NewGuid());

        var act = () => _service.UploadExamImportAsync(input);

        var ex = await act.Should().ThrowAsync<ValidationException>();
        ex.Which.Errors.Should().ContainKey("SubjectId");
    }

    [Fact]
    public async Task UploadExamImport_SubjectNotFound_ThrowsBadRequestInvalidSubject()
    {
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var subjectId = Guid.NewGuid();
        SetupAuthenticatedTeacher(userId, teacherId);

        _subjectRepositoryMock
            .Setup(x => x.GetByIdAsync(subjectId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((Subject?)null);

        using var stream = new MemoryStream();
        var input = new UploadExamImportInput(
            stream, "sample.pdf", "application/pdf", 100,
            "Math Exam", subjectId, "Grade10", Guid.NewGuid());

        var act = () => _service.UploadExamImportAsync(input);

        var ex = await act.Should().ThrowAsync<BadRequestException>();
        ex.Which.Code.Should().Be("INVALID_SUBJECT");
    }

    [Fact]
    public async Task UploadExamImport_DeletedSubject_ThrowsBadRequestInvalidSubject()
    {
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var subjectId = Guid.NewGuid();
        SetupAuthenticatedTeacher(userId, teacherId);
        SetupSubject(subjectId, isDeleted: true);

        using var stream = new MemoryStream();
        var input = new UploadExamImportInput(
            stream, "sample.pdf", "application/pdf", 100,
            "Math Exam", subjectId, "Grade10", Guid.NewGuid());

        var act = () => _service.UploadExamImportAsync(input);

        var ex = await act.Should().ThrowAsync<BadRequestException>();
        ex.Which.Code.Should().Be("INVALID_SUBJECT");
    }

    [Fact]
    public async Task UploadExamImport_InactiveSubject_RejectsBeforeFileOrStorageWork()
    {
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var subjectId = Guid.NewGuid();
        SetupAuthenticatedTeacher(userId, teacherId);
        SetupSubject(subjectId, isDeleted: false, status: SubjectStatus.Inactive);

        using var stream = new MemoryStream("%PDF-"u8.ToArray());
        var input = new UploadExamImportInput(
            stream,
            "sample.pdf",
            "application/pdf",
            stream.Length,
            "Math Exam",
            subjectId,
            ClassGradeLevels.Grade10,
            Guid.NewGuid());

        var act = () => _service.UploadExamImportAsync(input);

        var ex = await act.Should().ThrowAsync<BadRequestException>();
        ex.Which.Code.Should().Be("INVALID_SUBJECT");
        _fileValidatorMock.Verify(
            x => x.Validate(It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<long>()),
            Times.Never);
        _examImportJobRepositoryMock.Verify(
            x => x.AddAsync(It.IsAny<ExamImportJob>(), It.IsAny<CancellationToken>()),
            Times.Never);
        _objectStorageServiceMock.Verify(
            x => x.UploadAsync(
                It.IsAny<Stream>(),
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public async Task UploadExamImport_EmptyGradeId_ThrowsValidationForGrade(string? gradeId)
    {
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var subjectId = Guid.NewGuid();
        SetupAuthenticatedTeacher(userId, teacherId);
        SetupSubject(subjectId, isDeleted: false);

        using var stream = new MemoryStream();
        var input = new UploadExamImportInput(
            stream, "sample.pdf", "application/pdf", 100,
            "Math Exam", subjectId, gradeId!, Guid.NewGuid());

        var act = () => _service.UploadExamImportAsync(input);

        var ex = await act.Should().ThrowAsync<ValidationException>();
        ex.Which.Errors.Should().ContainKey("GradeId");
    }

    [Theory]
    [InlineData("Grade99")]
    [InlineData("InvalidGrade")]
    [InlineData("Kindergarten")]
    public async Task UploadExamImport_InvalidGradeFormat_ThrowsBadRequestInvalidGrade(string gradeId)
    {
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var subjectId = Guid.NewGuid();
        SetupAuthenticatedTeacher(userId, teacherId);
        SetupSubject(subjectId, isDeleted: false);

        using var stream = new MemoryStream();
        var input = new UploadExamImportInput(
            stream, "sample.pdf", "application/pdf", 100,
            "Math Exam", subjectId, gradeId, Guid.NewGuid());

        var act = () => _service.UploadExamImportAsync(input);

        var ex = await act.Should().ThrowAsync<BadRequestException>();
        ex.Which.Code.Should().Be("INVALID_GRADE");
    }

    [Fact]
    public async Task UploadExamImport_EmptySessionId_ThrowsValidationForSession()
    {
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var subjectId = Guid.NewGuid();
        SetupAuthenticatedTeacher(userId, teacherId);
        SetupSubject(subjectId, isDeleted: false);

        using var stream = new MemoryStream();
        var input = new UploadExamImportInput(
            stream, "sample.pdf", "application/pdf", 100,
            "Math Exam", subjectId, "Grade10", Guid.Empty);

        var act = () => _service.UploadExamImportAsync(input);

        var ex = await act.Should().ThrowAsync<ValidationException>();
        ex.Which.Errors.Should().ContainKey("SessionId");
    }

    [Fact]
    public async Task UploadExamImport_SessionNotFound_ThrowsBadRequestInvalidSession()
    {
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var subjectId = Guid.NewGuid();
        var sessionId = Guid.NewGuid();
        SetupAuthenticatedTeacher(userId, teacherId);
        SetupSubject(subjectId, isDeleted: false);

        _scheduleRepositoryMock
            .Setup(x => x.GetSessionWithDetailsAsync(sessionId, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync((ClassSession?)null);

        using var stream = new MemoryStream();
        var input = new UploadExamImportInput(
            stream, "sample.pdf", "application/pdf", 100,
            "Math Exam", subjectId, "Grade10", sessionId);

        var act = () => _service.UploadExamImportAsync(input);

        var ex = await act.Should().ThrowAsync<BadRequestException>();
        ex.Which.Code.Should().Be("INVALID_SESSION");
    }

    [Fact]
    public async Task UploadExamImport_DeletedSession_ThrowsBadRequestInvalidSession()
    {
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var subjectId = Guid.NewGuid();
        var sessionId = Guid.NewGuid();
        SetupAuthenticatedTeacher(userId, teacherId);
        SetupSubject(subjectId, isDeleted: false);
        SetupSession(sessionId, teacherId, subjectId, ClassGradeLevels.Grade10, isDeleted: true);

        using var stream = new MemoryStream();
        var input = new UploadExamImportInput(
            stream, "sample.pdf", "application/pdf", 100,
            "Math Exam", subjectId, "Grade10", sessionId);

        var act = () => _service.UploadExamImportAsync(input);

        var ex = await act.Should().ThrowAsync<BadRequestException>();
        ex.Which.Code.Should().Be("INVALID_SESSION");
    }

    [Fact]
    public async Task UploadExamImport_SessionClassNotOwnedByTeacher_ThrowsForbiddenException()
    {
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var otherTeacherId = Guid.NewGuid();
        var subjectId = Guid.NewGuid();
        var sessionId = Guid.NewGuid();

        SetupAuthenticatedTeacher(userId, teacherId);
        SetupSubject(subjectId, isDeleted: false);
        SetupSession(sessionId, otherTeacherId, subjectId, ClassGradeLevels.Grade10, isDeleted: false);

        using var stream = new MemoryStream();
        var input = new UploadExamImportInput(
            stream, "sample.pdf", "application/pdf", 100,
            "Math Exam", subjectId, "Grade10", sessionId);

        var act = () => _service.UploadExamImportAsync(input);

        await act.Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task UploadExamImport_SessionSubjectMismatch_ThrowsBadRequestInvalidSubject()
    {
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var subjectId = Guid.NewGuid();
        var differentSubjectId = Guid.NewGuid();
        var sessionId = Guid.NewGuid();

        SetupAuthenticatedTeacher(userId, teacherId);
        SetupSubject(subjectId, isDeleted: false);
        SetupSession(sessionId, teacherId, differentSubjectId, ClassGradeLevels.Grade10, isDeleted: false);

        using var stream = new MemoryStream();
        var input = new UploadExamImportInput(
            stream, "sample.pdf", "application/pdf", 100,
            "Math Exam", subjectId, "Grade10", sessionId);

        var act = () => _service.UploadExamImportAsync(input);

        var ex = await act.Should().ThrowAsync<BadRequestException>();
        ex.Which.Code.Should().Be("INVALID_SUBJECT");
    }

    [Fact]
    public async Task UploadExamImport_SessionGradeMismatch_ThrowsBadRequestInvalidGrade()
    {
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var subjectId = Guid.NewGuid();
        var sessionId = Guid.NewGuid();

        SetupAuthenticatedTeacher(userId, teacherId);
        SetupSubject(subjectId, isDeleted: false);
        SetupSession(sessionId, teacherId, subjectId, ClassGradeLevels.Grade10, isDeleted: false);

        using var stream = new MemoryStream();
        var input = new UploadExamImportInput(
            stream, "sample.pdf", "application/pdf", 100,
            "Math Exam", subjectId, "Grade11", sessionId);

        var act = () => _service.UploadExamImportAsync(input);

        var ex = await act.Should().ThrowAsync<BadRequestException>();
        ex.Which.Code.Should().Be("INVALID_GRADE");
    }

    [Fact]
    public async Task UploadExamImport_FileValidationFailure_PropagatesException()
    {
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var subjectId = Guid.NewGuid();
        var sessionId = Guid.NewGuid();

        SetupAuthenticatedTeacher(userId, teacherId);
        SetupSubject(subjectId, isDeleted: false);
        SetupSession(sessionId, teacherId, subjectId, ClassGradeLevels.Grade10, isDeleted: false);

        using var stream = new MemoryStream();
        var input = new UploadExamImportInput(
            stream, "invalid.pdf", "application/pdf", 100,
            "Math Exam", subjectId, "Grade10", sessionId);

        _fileValidatorMock
            .Setup(x => x.Validate(stream, "invalid.pdf", "application/pdf", 100))
            .Throws(new BadRequestException("Tệp PDF không hợp lệ.", "INVALID_EXAM_FILE"));

        var act = () => _service.UploadExamImportAsync(input);

        var ex = await act.Should().ThrowAsync<BadRequestException>();
        ex.Which.Code.Should().Be("INVALID_EXAM_FILE");
    }

    [Fact]
    public async Task UploadExamImport_ClientPath_NormalizesToBaseFileNameEverywhere()
    {
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var subjectId = Guid.NewGuid();
        var sessionId = Guid.NewGuid();
        SetupAuthenticatedTeacher(userId, teacherId);
        SetupSubject(subjectId, isDeleted: false);
        SetupSession(sessionId, teacherId, subjectId, ClassGradeLevels.Grade10, isDeleted: false);

        ExamImportJob? addedJob = null;
        _examImportJobRepositoryMock
            .Setup(x => x.AddAsync(It.IsAny<ExamImportJob>(), It.IsAny<CancellationToken>()))
            .Callback<ExamImportJob, CancellationToken>((job, _) => addedJob = job)
            .Returns(Task.CompletedTask);
        _objectStorageServiceMock
            .Setup(x => x.UploadAsync(
                It.IsAny<Stream>(),
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync("stored");

        using var stream = new MemoryStream("%PDF-"u8.ToArray());
        var input = new UploadExamImportInput(
            stream,
            @"C:\fakepath\..\private\semester-exam.pdf",
            "application/pdf",
            stream.Length,
            "Math Exam",
            subjectId,
            ClassGradeLevels.Grade10,
            sessionId,
            Guid.NewGuid());

        var result = await _service.UploadExamImportAsync(input);

        result.FileName.Should().Be("semester-exam.pdf");
        result.OriginalKey.Should().Be($"imports/{result.JobId}/original/source.pdf");
        result.OriginalKey.Should().NotContain("private");
        addedJob.Should().NotBeNull();
        addedJob!.OriginalFileName.Should().Be("semester-exam.pdf");
        _fileValidatorMock.Verify(
            x => x.Validate(stream, "semester-exam.pdf", "application/pdf", stream.Length),
            Times.Once);
    }

    private void SetupAuthenticatedTeacher(Guid userId, Guid teacherId)
    {
        _currentUserMock.Setup(x => x.IsAuthenticated).Returns(true);
        _currentUserMock.Setup(x => x.UserId).Returns(userId);

        var teacherProfile = new TeacherProfile
        {
            TeacherId = teacherId,
            UserId = userId
        };

        _userRepositoryMock
            .Setup(x => x.GetTeacherProfileByUserIdAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(teacherProfile);
    }

    private void SetupSubject(
        Guid subjectId,
        bool isDeleted,
        SubjectStatus status = SubjectStatus.Active)
    {
        var subject = new Subject
        {
            SubjectId = subjectId,
            SubjectName = "Toán học",
            IsDeleted = isDeleted,
            Status = status.ToString()
        };

        _subjectRepositoryMock
            .Setup(x => x.GetByIdAsync(subjectId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(subject);
    }

    private void SetupSession(Guid sessionId, Guid teacherId, Guid subjectId, string gradeLevel, bool isDeleted)
    {
        var classEntity = new ClassEntity
        {
            ClassId = Guid.NewGuid(),
            TeacherId = teacherId,
            SubjectId = subjectId,
            GradeLevel = gradeLevel,
            ClassName = "Lớp Toán 10A"
        };

        var session = new ClassSession
        {
            SessionId = sessionId,
            ClassId = classEntity.ClassId,
            Class = classEntity,
            IsDeleted = isDeleted
        };

        _scheduleRepositoryMock
            .Setup(x => x.GetSessionWithDetailsAsync(sessionId, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(session);
    }

    [Fact]
    public async Task UploadExamImport_FinalDatabaseSaveFails_RollsBackDeletesObjectAndMarksJobFailed()
    {
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var subjectId = Guid.NewGuid();
        var sessionId = Guid.NewGuid();
        var gradeLevel = ClassGradeLevels.Grade10;

        SetupAuthenticatedTeacher(userId, teacherId);
        SetupSubject(subjectId, isDeleted: false);
        SetupSession(sessionId, teacherId, subjectId, gradeLevel, isDeleted: false);

        ExamImportJob? persistedUploadingJob = null;
        _examImportJobRepositoryMock
            .Setup(x => x.AddAsync(It.IsAny<ExamImportJob>(), It.IsAny<CancellationToken>()))
            .Callback<ExamImportJob, CancellationToken>((job, _) =>
            {
                persistedUploadingJob = new ExamImportJob
                {
                    JobId = job.JobId,
                    DocumentId = job.DocumentId,
                    TeacherId = job.TeacherId,
                    ExamName = job.ExamName,
                    SubjectId = job.SubjectId,
                    GradeId = job.GradeId,
                    SessionId = job.SessionId,
                    OriginalFileName = job.OriginalFileName,
                    OriginalBucket = job.OriginalBucket,
                    OriginalKey = job.OriginalKey,
                    Status = ExamImportStatus.Uploading,
                    Progress = 5,
                    CurrentStage = "uploading"
                };
            })
            .Returns(Task.CompletedTask);
        _examImportJobRepositoryMock
            .Setup(x => x.GetByIdAsync(It.IsAny<Guid>(), false, CancellationToken.None))
            .ReturnsAsync(() => persistedUploadingJob);
        _outboxRepositoryMock
            .Setup(x => x.AddAsync(It.IsAny<OutboxMessage>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        _objectStorageServiceMock
            .Setup(x => x.UploadAsync(
                It.IsAny<Stream>(),
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync("stored");
        _unitOfWorkMock
            .Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(1);
        _unitOfWorkMock
            .SetupSequence(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(1)
            .ThrowsAsync(new InvalidOperationException("DB finalization failed"))
            .ReturnsAsync(1);

        using var stream = new MemoryStream("%PDF-"u8.ToArray());
        var input = new UploadExamImportInput(
            stream,
            "midterm_exam.pdf",
            "application/pdf",
            stream.Length,
            "Đề thi giữa kỳ Toán 10",
            subjectId,
            gradeLevel,
            sessionId,
            Guid.NewGuid());

        var act = () => _service.UploadExamImportAsync(input);

        await act.Should().ThrowAsync<ServiceUnavailableException>()
            .WithMessage("Không thể xếp hàng tệp đề thi để xử lý.");

        persistedUploadingJob.Should().NotBeNull();
        persistedUploadingJob!.Status.Should().Be(ExamImportStatus.Failed);
        persistedUploadingJob.ErrorCode.Should().Be(ExamImportErrorSanitizer.DispatchFailureCode);
        persistedUploadingJob.ErrorMessage.Should().Be(ExamImportErrorSanitizer.DispatchFailureMessage);
        persistedUploadingJob.OriginalBucket.Should().BeNull();
        persistedUploadingJob.OriginalKey.Should().BeNull();

        var expectedKey = $"imports/{persistedUploadingJob.JobId}/original/source.pdf";
        _objectStorageServiceMock.Verify(
            x => x.DeleteAsync("test-exam-bucket", expectedKey, CancellationToken.None),
            Times.Once);
        _transactionMock.Verify(t => t.RollbackAsync(CancellationToken.None), Times.Once);
        _transactionMock.Verify(t => t.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
        _unitOfWorkMock.Verify(u => u.ClearTrackedChanges(), Times.Exactly(2));
        _unitOfWorkMock.Verify(
            u => u.SaveChangesAsync(It.IsAny<CancellationToken>()),
            Times.Exactly(3));
    }

    [Fact]
    public async Task UploadExamImport_CommitThrowsButDatabaseShowsReady_ReturnsSuccessWithoutDeletingObject()
    {
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var subjectId = Guid.NewGuid();
        var sessionId = Guid.NewGuid();
        SetupAuthenticatedTeacher(userId, teacherId);
        SetupSubject(subjectId, isDeleted: false);
        SetupSession(sessionId, teacherId, subjectId, ClassGradeLevels.Grade10, isDeleted: false);

        ExamImportJob? persistedJob = null;
        _examImportJobRepositoryMock
            .Setup(x => x.AddAsync(It.IsAny<ExamImportJob>(), It.IsAny<CancellationToken>()))
            .Callback<ExamImportJob, CancellationToken>((job, _) => persistedJob = job)
            .Returns(Task.CompletedTask);
        _examImportJobRepositoryMock
            .Setup(x => x.GetByIdAsync(It.IsAny<Guid>(), false, CancellationToken.None))
            .ReturnsAsync(() => persistedJob);
        _objectStorageServiceMock
            .Setup(x => x.UploadAsync(
                It.IsAny<Stream>(),
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync("stored");
        _transactionMock
            .Setup(t => t.CommitAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("commit acknowledgement lost"));

        using var stream = new MemoryStream("%PDF-"u8.ToArray());
        var input = new UploadExamImportInput(
            stream,
            "exam.pdf",
            "application/pdf",
            stream.Length,
            "Math Exam",
            subjectId,
            ClassGradeLevels.Grade10,
            sessionId,
            Guid.NewGuid());

        var result = await _service.UploadExamImportAsync(input);

        persistedJob.Should().NotBeNull();
        persistedJob!.Status.Should().Be(ExamImportStatus.Queued);
        result.Status.Should().Be("QUEUED");
        result.JobId.Should().Be(persistedJob.JobId);
        _transactionMock.Verify(t => t.RollbackAsync(CancellationToken.None), Times.Once);
        _objectStorageServiceMock.Verify(
            x => x.DeleteAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Never);
        _unitOfWorkMock.Verify(u => u.ClearTrackedChanges(), Times.Once);
    }

    [Fact]
    public async Task GetJobStatus_ValidJob_ReturnsCorrectStatus()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var jobId = Guid.NewGuid();

        SetupAuthenticatedTeacher(userId, teacherId);

        var job = new ExamImportJob
        {
            JobId = jobId,
            TeacherId = teacherId,
            ExamName = "Đề kiểm tra 1 tiết",
            Status = ExamImportStatus.ReviewRequired,
            Progress = 100,
            CurrentStage = "reviewRequired",
            PreviewKey = "imports/preview.pdf",
            CompletedAt = DateTime.UtcNow
        };

        _examImportJobRepositoryMock
            .Setup(r => r.GetByIdAsync(jobId, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(job);

        // Act
        var result = await _service.GetJobStatusAsync(jobId);

        // Assert
        result.Should().NotBeNull();
        result.JobId.Should().Be(jobId);
        result.Status.Should().Be("REVIEW_REQUIRED");
        result.Progress.Should().Be(100);
        result.CurrentStage.Should().Be("reviewRequired");
        result.PreviewAvailable.Should().BeTrue();
        result.Error.Should().BeNull();
        result.CompletedAt.Should().NotBeNull();
    }

    [Fact]
    public async Task GetDraftsByClass_EmptyClassId_ThrowsBadRequest()
    {
        var act = () => _service.GetDraftsByClassAsync(Guid.Empty);

        await act.Should().ThrowAsync<BadRequestException>();
    }

    [Fact]
    public async Task GetDraftsByClass_ClassNotFound_ThrowsNotFound()
    {
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var classId = Guid.NewGuid();
        SetupAuthenticatedTeacher(userId, teacherId);
        _classRepositoryMock
            .Setup(repository => repository.GetByIdAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((ClassEntity?)null);

        var act = () => _service.GetDraftsByClassAsync(classId);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task GetDraftsByClass_ClassOwnedByOtherTeacher_ThrowsForbidden()
    {
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var classId = Guid.NewGuid();
        SetupAuthenticatedTeacher(userId, teacherId);
        _classRepositoryMock
            .Setup(repository => repository.GetByIdAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ClassEntity
            {
                ClassId = classId,
                TeacherId = Guid.NewGuid(),
                ClassName = "Other class"
            });

        var act = () => _service.GetDraftsByClassAsync(classId);

        await act.Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task GetDraftsByClass_ReturnsMappedDraftsWithoutQuestions()
    {
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var classId = Guid.NewGuid();
        var sessionId = Guid.NewGuid();
        var jobId = Guid.NewGuid();
        var createdAt = DateTime.UtcNow.AddHours(-2);
        SetupAuthenticatedTeacher(userId, teacherId);
        _classRepositoryMock
            .Setup(repository => repository.GetByIdAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ClassEntity
            {
                ClassId = classId,
                TeacherId = teacherId,
                ClassName = "Lớp Toán 10A"
            });

        _examImportJobRepositoryMock
            .Setup(repository => repository.GetDraftsByClassIdAsync(
                classId,
                teacherId,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                new ExamImportJob
                {
                    JobId = jobId,
                    TeacherId = teacherId,
                    SessionId = sessionId,
                    ExamName = "Kiểm tra chương 3",
                    Status = ExamImportStatus.ReviewRequired,
                    CreatedAt = createdAt,
                    Session = new ClassSession
                    {
                        SessionId = sessionId,
                        ClassId = classId,
                        StartDateTime = DateTime.UtcNow.AddDays(1),
                        EndDateTime = DateTime.UtcNow.AddDays(1).AddHours(1),
                        Status = SessionStatus.Scheduled.ToString()
                    }
                }
            ]);

        var result = await _service.GetDraftsByClassAsync(classId);

        result.Should().ContainSingle();
        result[0].JobId.Should().Be(jobId);
        result[0].ClassId.Should().Be(classId);
        result[0].SessionId.Should().Be(sessionId);
        result[0].ExamName.Should().Be("Kiểm tra chương 3");
        result[0].Status.Should().Be(nameof(ExamImportStatus.ReviewRequired));
        result[0].CreatedAt.Should().Be(createdAt);
        result[0].Session.Should().NotBeNull();
        result[0].Session!.Status.Should().Be(SessionStatus.Scheduled.ToString());
        result[0].Session!.Lesson.Should().BeNull();
    }

    [Fact]
    public async Task GetDraftsByClass_KeepsUnnamedLessonWithNullTitle()
    {
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var classId = Guid.NewGuid();
        var lessonId = Guid.NewGuid();
        SetupAuthenticatedTeacher(userId, teacherId);
        _classRepositoryMock
            .Setup(repository => repository.GetByIdAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ClassEntity { ClassId = classId, TeacherId = teacherId });
        _examImportJobRepositoryMock
            .Setup(repository => repository.GetDraftsByClassIdAsync(classId, teacherId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([new ExamImportJob
            {
                TeacherId = teacherId,
                Status = ExamImportStatus.ReviewRequired,
                Session = new ClassSession
                {
                    SessionId = Guid.NewGuid(),
                    Lesson = new Lesson { LessonId = lessonId, Title = " " }
                }
            }]);

        var result = await _service.GetDraftsByClassAsync(classId);

        result.Should().ContainSingle();
        result[0].Session!.Lesson!.LessonId.Should().Be(lessonId);
        result[0].Session!.Lesson!.Title.Should().BeNull();
    }

    [Theory]
    [InlineData(ExamImportStatus.Queued, "QUEUED", 10, "queued")]
    [InlineData(ExamImportStatus.Processing, "PROCESSING", 55, "extracting")]
    [InlineData(ExamImportStatus.ReviewRequired, "REVIEW_REQUIRED", 100, "reviewRequired")]
    [InlineData(ExamImportStatus.Failed, "FAILED", 55, "failed")]
    public async Task GetJobStatus_PollingStates_ReturnExactApiContract(
        ExamImportStatus status,
        string expectedStatus,
        int progress,
        string stage)
    {
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var jobId = Guid.NewGuid();
        SetupAuthenticatedTeacher(userId, teacherId);

        var job = new ExamImportJob
        {
            JobId = jobId,
            TeacherId = teacherId,
            Status = status,
            Progress = progress,
            CurrentStage = stage,
            ErrorCode = status == ExamImportStatus.Failed ? "AI_PROCESSING_ERROR" : null,
            ErrorMessage = status == ExamImportStatus.Failed ? "raw provider detail" : null
        };
        _examImportJobRepositoryMock
            .Setup(repository => repository.GetByIdAsync(jobId, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(job);

        var result = await _service.GetJobStatusAsync(jobId);

        result.Status.Should().Be(expectedStatus);
        result.Progress.Should().Be(progress);
        result.CurrentStage.Should().Be(stage);
        if (status == ExamImportStatus.Failed)
        {
            result.Error.Should().NotBeNull();
            result.Error!.Message.Should().Be(ExamImportErrorSanitizer.AiFailureMessage);
        }
        else
        {
            result.Error.Should().BeNull();
        }
    }

    [Fact]
    public async Task GetJobStatus_JobNotFound_ThrowsNotFoundException()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var jobId = Guid.NewGuid();

        SetupAuthenticatedTeacher(userId, teacherId);

        _examImportJobRepositoryMock
            .Setup(r => r.GetByIdAsync(jobId, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync((ExamImportJob?)null);

        // Act
        var act = () => _service.GetJobStatusAsync(jobId);

        // Assert
        await act.Should().ThrowAsync<NotFoundException>()
            .WithMessage("Không tìm thấy tiến trình nhập đề thi.");
    }

    [Fact]
    public async Task GetJobStatus_OwnedByAnotherTeacher_ThrowsForbiddenException()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var anotherTeacherId = Guid.NewGuid();
        var jobId = Guid.NewGuid();

        SetupAuthenticatedTeacher(userId, teacherId);

        var job = new ExamImportJob
        {
            JobId = jobId,
            TeacherId = anotherTeacherId,
            ExamName = "Đề Toán lớp khác",
            Status = ExamImportStatus.Processing,
            Progress = 50
        };

        _examImportJobRepositoryMock
            .Setup(r => r.GetByIdAsync(jobId, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(job);

        // Act
        var act = () => _service.GetJobStatusAsync(jobId);

        // Assert
        await act.Should().ThrowAsync<ForbiddenException>()
            .WithMessage("Bạn không có quyền xem trạng thái của tiến trình này.");
    }

    [Fact]
    public async Task GetJobStatus_FailedJob_ReturnsErrorCodeAndSanitizedMessage()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var jobId = Guid.NewGuid();

        SetupAuthenticatedTeacher(userId, teacherId);

        var job = new ExamImportJob
        {
            JobId = jobId,
            TeacherId = teacherId,
            Status = ExamImportStatus.Failed,
            Progress = 30,
            ErrorCode = "OCR_ERROR",
            ErrorMessage = "Cannot parse scanned image."
        };

        _examImportJobRepositoryMock
            .Setup(r => r.GetByIdAsync(jobId, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(job);

        // Act
        var result = await _service.GetJobStatusAsync(jobId);

        // Assert
        result.Should().NotBeNull();
        result.Status.Should().Be("FAILED");
        result.Error.Should().NotBeNull();
        result.Error!.Code.Should().Be("OCR_ERROR");
        result.Error.Message.Should().Be(ExamImportErrorSanitizer.AiFailureMessage);
        result.Error.Message.Should().NotContain("Cannot parse scanned image");
    }

    private static UploadExamImportInput CreateDefaultInput(Stream stream)
    {
        return new UploadExamImportInput(
            stream,
            "sample.pdf",
            "application/pdf",
            stream.Length,
            "Exam Name",
            Guid.NewGuid(),
            "Grade10",
            Guid.NewGuid(),
            Guid.NewGuid());
    }
}
