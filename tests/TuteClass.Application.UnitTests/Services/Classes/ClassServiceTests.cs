using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.Classes;
using TuteClass.Application.Services.Classes.Models;
using TuteClass.Application.UnitTests.TestHelpers;
using TuteClass.Domain.Entities.Classes;
using TuteClass.Domain.Entities.Subjects;
using TuteClass.Domain.Entities.Users;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.UnitTests.Services.Classes;

public sealed class ClassServiceTests
{
    [Fact]
    public async Task GetStudentClassOverview_Unauthenticated_ThrowsUnauthorized()
    {
        var sut = CreateSut(
            Mock.Of<IClassRepository>(),
            Mock.Of<IUserRepository>(),
            MockCurrentUser.CreateAnonymous().Object);

        var act = () => sut.GetStudentClassOverviewAsync(new GetStudentClassOverviewInput(null));

        await act.Should().ThrowAsync<UnauthorizedException>();
    }

    [Fact]
    public async Task GetStudentClassOverview_TeacherWithoutStudentProfile_ThrowsForbidden()
    {
        var userId = Guid.NewGuid();
        var users = new Mock<IUserRepository>();
        users.Setup(x => x.GetByIdWithProfilesAsync(userId, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new User
            {
                UserId = userId,
                FullName = "Teacher",
                Email = "teacher@test.com",
                StudentProfile = null,
                TeacherProfile = new TeacherProfile { TeacherId = Guid.NewGuid(), UserId = userId }
            });

        var sut = CreateSut(
            Mock.Of<IClassRepository>(),
            users.Object,
            MockCurrentUser.CreateAuthenticated(userId).Object);

        var act = () => sut.GetStudentClassOverviewAsync(new GetStudentClassOverviewInput(null));

        await act.Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task GetStudentClassOverview_NoEnrollments_ReturnsEmpty()
    {
        var userId = Guid.NewGuid();
        var studentId = Guid.NewGuid();
        var users = SetupStudentUser(userId, studentId);
        var classes = new Mock<IClassRepository>();
        classes.Setup(x => x.GetActiveEnrollmentsForStudentAsync(studentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        var sut = CreateSut(classes.Object, users.Object, MockCurrentUser.CreateAuthenticated(userId).Object);

        var result = await sut.GetStudentClassOverviewAsync(new GetStudentClassOverviewInput(null));

        result.SelectedClassId.Should().BeNull();
        result.Classes.Should().BeEmpty();
        result.Overview.Should().BeNull();
    }

    [Fact]
    public async Task GetStudentClassOverview_HappyPath_SelectsFirstByJoinedAt()
    {
        var userId = Guid.NewGuid();
        var studentId = Guid.NewGuid();
        var classA = Guid.Parse("55555555-5555-5555-5555-555555555501");
        var classB = Guid.Parse("55555555-5555-5555-5555-555555555502");
        var users = SetupStudentUser(userId, studentId);

        var enrollments = new List<ClassStudent>
        {
            CreateEnrollment(classA, studentId, "Toán 9A", "Toán", "9", "Nguyễn Lan", DateTime.UtcNow.AddDays(-30)),
            CreateEnrollment(classB, studentId, "Anh giao tiếp ĐH", "Anh", "University", "Nguyễn Lan", DateTime.UtcNow.AddDays(-10))
        };

        var classes = new Mock<IClassRepository>();
        classes.Setup(x => x.GetActiveEnrollmentsForStudentAsync(studentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(enrollments);

        var sut = CreateSut(classes.Object, users.Object, MockCurrentUser.CreateAuthenticated(userId).Object);

        var result = await sut.GetStudentClassOverviewAsync(new GetStudentClassOverviewInput(null));

        result.SelectedClassId.Should().Be(classA);
        result.Classes.Should().HaveCount(2);
        result.Overview.Should().NotBeNull();
        result.Overview!.ClassName.Should().Be("Toán 9A");
        result.Overview.GradeLevel.Should().Be("9");
        result.Overview.TeacherDisplayName.Should().Be("Nguyễn Lan");
        result.Overview.Kpis.Grades.Available.Should().BeFalse();
        result.Overview.StudyPlan.Available.Should().BeFalse();
        result.Overview.Modals.ScheduleCalendar.Available.Should().BeFalse();
    }

    [Fact]
    public async Task GetStudentClassOverview_WithClassId_SelectsRequestedClass()
    {
        var userId = Guid.NewGuid();
        var studentId = Guid.NewGuid();
        var classA = Guid.NewGuid();
        var classB = Guid.NewGuid();
        var users = SetupStudentUser(userId, studentId);

        var enrollments = new List<ClassStudent>
        {
            CreateEnrollment(classA, studentId, "Toán 9A", "Toán", "9", "Nguyễn Lan", DateTime.UtcNow.AddDays(-30)),
            CreateEnrollment(classB, studentId, "Anh giao tiếp ĐH", "Anh", "University", "Nguyễn Lan", DateTime.UtcNow.AddDays(-10))
        };

        var classes = new Mock<IClassRepository>();
        classes.Setup(x => x.GetActiveEnrollmentsForStudentAsync(studentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(enrollments);

        var sut = CreateSut(classes.Object, users.Object, MockCurrentUser.CreateAuthenticated(userId).Object);

        var result = await sut.GetStudentClassOverviewAsync(new GetStudentClassOverviewInput(classB));

        result.SelectedClassId.Should().Be(classB);
        result.Overview!.ClassName.Should().Be("Anh giao tiếp ĐH");
        result.Overview.GradeLevel.Should().Be("University");
    }

    [Fact]
    public async Task GetStudentClassOverview_UnknownClassId_ThrowsNotFound()
    {
        var userId = Guid.NewGuid();
        var studentId = Guid.NewGuid();
        var classA = Guid.NewGuid();
        var users = SetupStudentUser(userId, studentId);

        var classes = new Mock<IClassRepository>();
        classes.Setup(x => x.GetActiveEnrollmentsForStudentAsync(studentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                CreateEnrollment(classA, studentId, "Toán 9A", "Toán", "9", "Nguyễn Lan", DateTime.UtcNow)
            ]);

        var sut = CreateSut(classes.Object, users.Object, MockCurrentUser.CreateAuthenticated(userId).Object);

        var act = () => sut.GetStudentClassOverviewAsync(new GetStudentClassOverviewInput(Guid.NewGuid()));

        await act.Should().ThrowAsync<NotFoundException>();
    }

    private static Mock<IUserRepository> SetupStudentUser(Guid userId, Guid studentId)
    {
        var users = new Mock<IUserRepository>();
        users.Setup(x => x.GetByIdWithProfilesAsync(userId, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new User
            {
                UserId = userId,
                FullName = "Minh Anh",
                Email = "student@test.com",
                StudentProfile = new StudentProfile { StudentId = studentId, UserId = userId }
            });
        return users;
    }

    private static ClassStudent CreateEnrollment(
        Guid classId,
        Guid studentId,
        string className,
        string subjectName,
        string gradeLevel,
        string teacherName,
        DateTime joinedAt)
    {
        var teacherUser = new User
        {
            UserId = Guid.NewGuid(),
            FullName = teacherName,
            Email = "teacher@test.com"
        };
        var teacher = new TeacherProfile
        {
            TeacherId = Guid.NewGuid(),
            UserId = teacherUser.UserId,
            User = teacherUser
        };
        var subject = new Subject
        {
            SubjectId = Guid.NewGuid(),
            SubjectName = subjectName,
            NormalizedName = subjectName.ToLowerInvariant(),
            Status = SubjectStatus.Active.ToString()
        };
        var cls = new ClassEntity
        {
            ClassId = classId,
            TeacherId = teacher.TeacherId,
            SubjectId = subject.SubjectId,
            ClassName = className,
            GradeLevel = gradeLevel,
            FeeType = ClassFeeType.Monthly.ToString(),
            FeeAmount = 1,
            Status = ClassStatus.Active.ToString(),
            Teacher = teacher,
            Subject = subject
        };

        return new ClassStudent
        {
            ClassStudentId = Guid.NewGuid(),
            ClassId = classId,
            StudentId = studentId,
            JoinedAt = joinedAt,
            Status = ClassStudentStatus.Active.ToString(),
            Class = cls
        };
    }

    private static ClassService CreateSut(
        IClassRepository classRepository,
        IUserRepository userRepository,
        TuteClass.Application.Common.Interfaces.ICurrentUser currentUser)
        => new(classRepository, userRepository, currentUser, NullLogger<ClassService>.Instance);
}
