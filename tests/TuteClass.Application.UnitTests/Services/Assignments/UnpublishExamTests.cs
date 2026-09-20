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
using TuteClass.Domain.Entities.ExamImports;
using TuteClass.Domain.Entities.Users;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.UnitTests.Services.Assignments;

public sealed class UnpublishExamTests
{
    private readonly Guid _userId = Guid.NewGuid();
    private readonly Guid _teacherId = Guid.NewGuid();
    private readonly Guid _classId = Guid.NewGuid();
    private readonly Guid _assignmentId = Guid.NewGuid();
    private readonly Guid _jobId = Guid.NewGuid();
    private readonly Mock<IAssignmentRepository> _assignmentRepository = new();
    private readonly Mock<IExamImportJobRepository> _jobRepository = new();
    private readonly Mock<IUnitOfWork> _unitOfWork = new();
    private readonly AssignmentService _service;

    public UnpublishExamTests()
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
            _assignmentRepository.Object,
            examImportJobRepository: _jobRepository.Object,
            unitOfWork: _unitOfWork.Object,
            storageOptions: Options.Create(new ObjectStorageOptions { BucketName = "test-bucket" }));
    }

    [Fact]
    public async Task Unpublish_WhenNoAttempts_MovesAssignmentToDraftAndReopensJob()
    {
        var assignment = PublishedAssignment();
        var job = PublishedJob();
        _assignmentRepository
            .Setup(repository => repository.GetAssignmentByIdAsync(_assignmentId, false, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(assignment);
        _assignmentRepository
            .Setup(repository => repository.HasAttemptsAsync(_assignmentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);
        _jobRepository
            .Setup(repository => repository.GetByAssignmentIdAsync(_assignmentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(job);
        _jobRepository
            .Setup(repository => repository.GetByIdAsync(_jobId, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(job);

        var result = await _service.UnpublishExamAsync(_assignmentId);

        result.JobId.Should().Be(_jobId);
        result.AssignmentStatus.Should().Be(AssignmentStatuses.Draft);
        result.JobStatus.Should().Be(ExamImportStatus.ReviewRequired.ToApiValue());
        assignment.Status.Should().Be(AssignmentStatuses.Draft);
        job.Status.Should().Be(ExamImportStatus.ReviewRequired);
        job.AssignmentId.Should().Be(_assignmentId);
    }

    [Fact]
    public async Task Unpublish_WhenAttemptsExist_ThrowsConflict()
    {
        _assignmentRepository
            .Setup(repository => repository.GetAssignmentByIdAsync(_assignmentId, false, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(PublishedAssignment());
        _assignmentRepository
            .Setup(repository => repository.HasAttemptsAsync(_assignmentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        var act = () => _service.UnpublishExamAsync(_assignmentId);

        var exception = await act.Should().ThrowAsync<ConflictException>();
        exception.Which.Code.Should().Be("ASSIGNMENT_HAS_ATTEMPTS");
    }

    private Assignment PublishedAssignment() => new()
    {
        AssignmentId = _assignmentId,
        ClassId = _classId,
        Status = AssignmentStatuses.Published,
        Class = new ClassEntity { ClassId = _classId, TeacherId = _teacherId, ClassName = "Toán 9A" }
    };

    private ExamImportJob PublishedJob() => new()
    {
        JobId = _jobId,
        TeacherId = _teacherId,
        AssignmentId = _assignmentId,
        Status = ExamImportStatus.Published
    };
}
