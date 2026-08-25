using FluentAssertions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.ExamImports;
using TuteClass.Application.Services.ExamImports.Models;
using TuteClass.Domain.Entities.Classes;
using TuteClass.Domain.Entities.ExamImports;
using TuteClass.Domain.Entities.Messaging;
using TuteClass.Domain.Entities.Schedules;
using TuteClass.Domain.Entities.Subjects;
using TuteClass.Domain.Entities.Users;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.UnitTests.Services.ExamImports;

public sealed class ExamImportServiceTests
{
    private readonly Mock<ICurrentUser> _currentUserMock = new();
    private readonly Mock<IUserRepository> _userRepositoryMock = new();
    private readonly Mock<ISubjectRepository> _subjectRepositoryMock = new();
    private readonly Mock<IScheduleRepository> _scheduleRepositoryMock = new();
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
    private readonly Mock<ILogger<ExamImportService>> _loggerMock = new();

    private readonly ExamImportService _service;

    public ExamImportServiceTests()
    {
        _unitOfWorkMock
            .Setup(u => u.BeginTransactionAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(_transactionMock.Object);

        _unitOfWorkMock
            .Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(1);

        _service = new ExamImportService(
            _currentUserMock.Object,
            _userRepositoryMock.Object,
            _subjectRepositoryMock.Object,
            _scheduleRepositoryMock.Object,
            _examImportJobRepositoryMock.Object,
            _outboxRepositoryMock.Object,
            _unitOfWorkMock.Object,
            _fileValidatorMock.Object,
            _objectStorageServiceMock.Object,
            _storageOptions,
            _loggerMock.Object);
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
            .Setup(x => x.UpdateAsync(It.IsAny<ExamImportJob>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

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
            sessionId);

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
        savedOutbox.EventType.Should().Be("ExamImport.ProcessRequested");
        savedOutbox.Status.Should().Be(OutboxMessageStatus.Pending);
        savedOutbox.Payload.Should().Contain(result.JobId.ToString());
        savedOutbox.Payload.Should().Contain("test-exam-bucket");

        _transactionMock.Verify(t => t.CommitAsync(It.IsAny<CancellationToken>()), Times.Once);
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
            .Setup(x => x.UpdateAsync(It.IsAny<ExamImportJob>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        using var stream = new MemoryStream("PK\x03\x04"u8.ToArray());
        var input = new UploadExamImportInput(
            stream,
            "MidtermDoc.DOCX",
            "application/octet-stream",
            stream.Length,
            "Đề thi giữa kỳ Toán 10",
            subjectId,
            gradeLevel,
            sessionId);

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
    public async Task UploadExamImport_StorageUploadFails_MarksJobAsFailed_And_RethrowsException()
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
            .Setup(x => x.UpdateAsync(It.IsAny<ExamImportJob>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        _objectStorageServiceMock
            .Setup(x => x.UploadAsync(
                It.IsAny<Stream>(),
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("Connection timeout to S3"));

        using var stream = new MemoryStream("%PDF-"u8.ToArray());
        var input = new UploadExamImportInput(
            stream,
            "exam.pdf",
            "application/pdf",
            stream.Length,
            "Đề thi",
            subjectId,
            gradeLevel,
            sessionId);

        // Act
        var act = () => _service.UploadExamImportAsync(input);

        // Assert
        await act.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("Connection timeout to S3");

        savedJob.Should().NotBeNull();
        savedJob!.Status.Should().Be(ExamImportStatus.Failed);
        savedJob.ErrorCode.Should().Be("STORAGE_UPLOAD_FAILED");
        savedJob.ErrorMessage.Should().Contain("Connection timeout to S3");
        savedJob.CompletedAt.Should().NotBeNull();

        _examImportJobRepositoryMock.Verify(
            x => x.UpdateAsync(It.Is<ExamImportJob>(j => j.Status == ExamImportStatus.Failed), It.IsAny<CancellationToken>()),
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
    public async Task UploadExamImport_EmptyExamName_ThrowsBadRequestInvalidExamName(string examName)
    {
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        SetupAuthenticatedTeacher(userId, teacherId);

        using var stream = new MemoryStream();
        var input = new UploadExamImportInput(
            stream, "sample.pdf", "application/pdf", 100,
            examName, Guid.NewGuid(), "Grade10", Guid.NewGuid());

        var act = () => _service.UploadExamImportAsync(input);

        var ex = await act.Should().ThrowAsync<BadRequestException>();
        ex.Which.Code.Should().Be("INVALID_EXAM_NAME");
    }

    [Fact]
    public async Task UploadExamImport_EmptySubjectId_ThrowsBadRequestInvalidSubject()
    {
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        SetupAuthenticatedTeacher(userId, teacherId);

        using var stream = new MemoryStream();
        var input = new UploadExamImportInput(
            stream, "sample.pdf", "application/pdf", 100,
            "Math Exam", Guid.Empty, "Grade10", Guid.NewGuid());

        var act = () => _service.UploadExamImportAsync(input);

        var ex = await act.Should().ThrowAsync<BadRequestException>();
        ex.Which.Code.Should().Be("INVALID_SUBJECT");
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

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public async Task UploadExamImport_EmptyGradeId_ThrowsBadRequestInvalidGrade(string? gradeId)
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

        var ex = await act.Should().ThrowAsync<BadRequestException>();
        ex.Which.Code.Should().Be("INVALID_GRADE");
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
    public async Task UploadExamImport_EmptySessionId_ThrowsBadRequestInvalidSession()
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

        var ex = await act.Should().ThrowAsync<BadRequestException>();
        ex.Which.Code.Should().Be("INVALID_SESSION");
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

    private void SetupSubject(Guid subjectId, bool isDeleted)
    {
        var subject = new Subject
        {
            SubjectId = subjectId,
            SubjectName = "Toán học",
            IsDeleted = isDeleted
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
    public async Task UploadExamImport_WhenTransactionFails_RollsBackTransactionAndThrows()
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

        _unitOfWorkMock
            .Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("DB error"));

        using var stream = new MemoryStream("%PDF-"u8.ToArray());
        var input = new UploadExamImportInput(
            stream,
            "midterm_exam.pdf",
            "application/pdf",
            stream.Length,
            "Đề thi giữa kỳ Toán 10",
            subjectId,
            gradeLevel,
            sessionId);

        // Act
        var act = () => _service.UploadExamImportAsync(input);

        // Assert
        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("DB error");
        _transactionMock.Verify(t => t.RollbackAsync(It.IsAny<CancellationToken>()), Times.Once);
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
            CurrentStage = "ReviewRequired",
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
        result.Status.Should().Be("REVIEWREQUIRED");
        result.Progress.Should().Be(100);
        result.CurrentStage.Should().Be("ReviewRequired");
        result.PreviewAvailable.Should().BeTrue();
        result.Error.Should().BeNull();
        result.CompletedAt.Should().NotBeNull();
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
        result.Error.Message.Should().Be("Cannot parse scanned image.");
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
            Guid.NewGuid());
    }
}
