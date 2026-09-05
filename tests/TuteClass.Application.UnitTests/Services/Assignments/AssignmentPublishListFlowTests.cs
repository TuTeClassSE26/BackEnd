using System.Text;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.Assignments;
using TuteClass.Application.Services.Assignments.Models;
using TuteClass.Application.Services.ExamImports;
using TuteClass.Application.Services.ExamImports.Models;
using TuteClass.Application.Services.StudentExams;
using TuteClass.Application.UnitTests.TestHelpers;
using TuteClass.Domain.Entities.Assignments;
using TuteClass.Domain.Entities.Classes;
using TuteClass.Domain.Entities.ExamImports;
using TuteClass.Domain.Entities.Schedules;
using TuteClass.Domain.Entities.Subjects;
using TuteClass.Domain.Entities.Users;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.UnitTests.Services.Assignments;

public sealed class AssignmentPublishListFlowTests
{
    [Fact]
    public async Task PublishToTeacherListToStudentList_SessionWithoutLesson_IsVisibleToEnrolledStudentOnly()
    {
        var teacherUserId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var studentUserId = Guid.NewGuid();
        var studentId = Guid.NewGuid();
        var outsiderStudentUserId = Guid.NewGuid();
        var outsiderStudentId = Guid.NewGuid();
        var classId = Guid.NewGuid();
        var sessionId = Guid.NewGuid();
        var jobId = Guid.NewGuid();

        var teacherProfile = new TeacherProfile { TeacherId = teacherId, UserId = teacherUserId };
        var studentProfile = new StudentProfile { StudentId = studentId, UserId = studentUserId };
        var outsiderStudentProfile = new StudentProfile { StudentId = outsiderStudentId, UserId = outsiderStudentUserId };

        var assignments = new Dictionary<Guid, Assignment>();
        var job = new ExamImportJob
        {
            JobId = jobId,
            TeacherId = teacherId,
            ExamName = "Đề kiểm tra Toán",
            SessionId = sessionId,
            ResultBucket = "result-bucket",
            ResultKey = "result.json",
            Status = ExamImportStatus.Verified
        };

        var session = new ClassSession
        {
            SessionId = sessionId,
            ClassId = classId,
            Class = new ClassEntity
            {
                ClassId = classId,
                TeacherId = teacherId,
                ClassName = "Lớp 10A",
                Subject = new Subject { SubjectId = Guid.NewGuid(), SubjectName = "Toán" }
            },
            StartDateTime = DateTime.UtcNow.AddHours(1),
            EndDateTime = DateTime.UtcNow.AddHours(3),
            Status = SessionStatus.Scheduled.ToString(),
            Lesson = null
        };

        var aiResult = new ExamImportParsedResult(
            ExamName: "Đề kiểm tra Toán",
            Subject: "Toán",
            Grade: "10",
            DurationMinutes: 45,
            TotalScore: 10.0m,
            Questions:
            [
                new ExamImportParsedQuestion(
                    QuestionId: Guid.NewGuid(),
                    OrderIndex: 1,
                    QuestionType: "MCQ",
                    Content: "2 + 2 = ?",
                    Score: 10.0m,
                    Explanation: null,
                    Choices:
                    [
                        new ExamImportParsedChoice(Guid.NewGuid(), "4", true, 1),
                        new ExamImportParsedChoice(Guid.NewGuid(), "5", false, 2)
                    ],
                    Options: null,
                    ReviewIssues: null)
            ],
            ReviewIssues: []);

        var userRepoMock = new Mock<IUserRepository>();
        userRepoMock
            .Setup(repository => repository.GetTeacherProfileByUserIdAsync(teacherUserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(teacherProfile);
        userRepoMock
            .Setup(repository => repository.GetStudentProfileByUserIdAsync(studentUserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(studentProfile);
        userRepoMock
            .Setup(repository => repository.GetStudentProfileByUserIdAsync(outsiderStudentUserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(outsiderStudentProfile);

        var classRepoMock = new Mock<IClassRepository>();
        classRepoMock
            .Setup(repository => repository.GetByIdAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(session.Class);

        var jobRepoMock = new Mock<IExamImportJobRepository>();
        jobRepoMock
            .Setup(repository => repository.GetByIdAsync(jobId, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(job);
        jobRepoMock
            .Setup(repository => repository.GetCorrectionsByJobIdAsync(jobId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        var scheduleRepoMock = new Mock<IScheduleRepository>();
        scheduleRepoMock
            .Setup(repository => repository.GetSessionWithDetailsAsync(sessionId, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(session);

        var assignmentRepoMock = new Mock<IAssignmentRepository>();
        assignmentRepoMock
            .Setup(repository => repository.AddAssignmentAsync(It.IsAny<Assignment>(), It.IsAny<CancellationToken>()))
            .Callback<Assignment, CancellationToken>((assignment, _) => assignments[assignment.AssignmentId] = assignment);
        assignmentRepoMock
            .Setup(repository => repository.GetTeacherAssignmentsByClassAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() =>
            {
                var classAssignments = assignments.Values
                    .Where(assignment => assignment.ClassId == classId)
                    .Select(assignment =>
                    {
                        assignment.Session = session;
                        return assignment;
                    })
                    .OrderByDescending(assignment => assignment.CreatedAt)
                    .ToList();

                return new TeacherAssignmentListQueryResult(
                    classAssignments,
                    TotalStudentCount: 1,
                    new Dictionary<Guid, TeacherAssignmentAttemptStats>(),
                    new Dictionary<Guid, Guid>());
            });
        assignmentRepoMock
            .Setup(repository => repository.GetPublishedExamsForStudentAsync(studentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => assignments.Values
                .Where(assignment => assignment.IsExam && assignment.Status == AssignmentStatuses.Published)
                .ToList());
        assignmentRepoMock
            .Setup(repository => repository.GetPublishedExamsForStudentAsync(outsiderStudentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        var unitOfWorkMock = new Mock<IUnitOfWork>();
        unitOfWorkMock
            .Setup(unitOfWork => unitOfWork.BeginTransactionAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Mock<IApplicationTransaction>().Object);

        var storageMock = new Mock<IObjectStorageService>();
        storageMock
            .Setup(storage => storage.DownloadAsync("result-bucket", "result.json", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MemoryStream(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(aiResult))));

        var teacherCurrentUser = MockCurrentUser.CreateAuthenticated(teacherUserId);
        var publishService = new ExamPublishService(
            teacherCurrentUser.Object,
            userRepoMock.Object,
            scheduleRepoMock.Object,
            jobRepoMock.Object,
            assignmentRepoMock.Object,
            unitOfWorkMock.Object,
            storageMock.Object,
            Options.Create(new ObjectStorageOptions { BucketName = "test-bucket" }),
            NullLogger<ExamPublishService>.Instance);

        var publishedExam = await publishService.PublishExamAsync(
            jobId,
            new PublishExamInput(
                SessionId: sessionId,
                Deadline: DateTime.UtcNow.AddHours(4),
                DurationMinutes: 45));

        var createdAssignment = assignments[publishedExam.ExamId];
        createdAssignment.SessionId.Should().Be(sessionId);
        createdAssignment.LessonId.Should().BeNull();
        createdAssignment.Status.Should().Be(AssignmentStatuses.Published);

        var assignmentService = new AssignmentService(
            teacherCurrentUser.Object,
            userRepoMock.Object,
            classRepoMock.Object,
            assignmentRepoMock.Object,
            NullLogger<AssignmentService>.Instance);

        var teacherAssignments = await assignmentService.GetTeacherAssignmentsByClassAsync(classId);
        teacherAssignments.Should().ContainSingle();
        teacherAssignments[0].SessionId.Should().Be(sessionId);
        teacherAssignments[0].LessonId.Should().BeNull();
        teacherAssignments[0].Session.Should().NotBeNull();
        teacherAssignments[0].Session!.Lesson.Should().BeNull();
        teacherAssignments[0].TotalStudentCount.Should().Be(1);

        var studentCurrentUser = MockCurrentUser.CreateAuthenticated(studentUserId);
        var studentExamService = new StudentExamService(
            studentCurrentUser.Object,
            userRepoMock.Object,
            assignmentRepoMock.Object,
            new GradingService(),
            unitOfWorkMock.Object,
            NullLogger<StudentExamService>.Instance);

        var enrolledStudentExams = await studentExamService.GetPublishedExamsAsync();
        enrolledStudentExams.Should().ContainSingle(exam => exam.ExamId == publishedExam.ExamId);

        var outsiderCurrentUser = MockCurrentUser.CreateAuthenticated(outsiderStudentUserId);
        var outsiderStudentExamService = new StudentExamService(
            outsiderCurrentUser.Object,
            userRepoMock.Object,
            assignmentRepoMock.Object,
            new GradingService(),
            unitOfWorkMock.Object,
            NullLogger<StudentExamService>.Instance);

        var outsiderStudentExams = await outsiderStudentExamService.GetPublishedExamsAsync();
        outsiderStudentExams.Should().BeEmpty();
    }
}
