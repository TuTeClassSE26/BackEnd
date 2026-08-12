using FluentAssertions;
using Microsoft.Extensions.Logging;
using Moq;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.Classes;
using TuteClass.Application.Services.Classes.Models;
using TuteClass.Application.Services.Classes.Validators;
using TuteClass.Application.UnitTests.TestHelpers;
using TuteClass.Domain.Entities.Classes;
using TuteClass.Domain.Entities.Subjects;
using TuteClass.Domain.Entities.Users;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.UnitTests.Services.Classes;

public sealed class ClassServiceTests
{
    private readonly Mock<IClassRepository> _classRepositoryMock = new();
    private readonly Mock<ISubjectRepository> _subjectRepositoryMock = new();
    private readonly Mock<IUserRepository> _userRepositoryMock = new();
    private readonly Mock<IUnitOfWork> _unitOfWorkMock = new();
    private readonly Mock<IFileStorage> _fileStorageMock = new();
    private readonly Mock<ILogger<ClassService>> _loggerMock = new();
    private readonly CreateClassInputValidator _validator = new();
    private readonly UploadClassImageInputValidator _uploadImageValidator = new();

    private ClassService CreateSut(ICurrentUser currentUser)
    {
        return new ClassService(
            _classRepositoryMock.Object,
            _subjectRepositoryMock.Object,
            _userRepositoryMock.Object,
            _unitOfWorkMock.Object,
            currentUser,
            _fileStorageMock.Object,
            _validator,
            _uploadImageValidator,
            _loggerMock.Object);
    }

    [Fact]
    public async Task CreateClassAsync_TeacherCreatesClassSuccessfully_ShouldReturn201Data()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var subjectId = Guid.NewGuid();
        var currentUser = MockCurrentUser.CreateAuthenticated(userId).Object;

        var teacherProfile = new TeacherProfile
        {
            TeacherId = teacherId,
            UserId = userId
        };

        var subject = new Subject
        {
            SubjectId = subjectId,
            SubjectName = "To├ín Hß╗ìc",
            NormalizedName = "toan hoc"
        };

        _userRepositoryMock
            .Setup(x => x.GetTeacherProfileByUserIdAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(teacherProfile);

        _subjectRepositoryMock
            .Setup(x => x.GetByIdAsync(subjectId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(subject);

        var input = new CreateClassInput(
            ClassName: "To├ín 12A1",
            ImageUrl: "https://example.com/image.jpg",
            SubjectId: subjectId,
            GradeLevel: ClassGradeLevels.Grade12,
            Description: "Lß╗¢p chuy├¬n to├ín",
            Settings: new ClassSettingsInput(
                RequireStudentApproval: true,
                AllowStudentLeave: false,
                AllowStudentViewGrades: true,
                AllowFeedActivity: true));

        var sut = CreateSut(currentUser);

        // Act
        var result = await sut.CreateClassAsync(input);

        // Assert
        result.Should().NotBeNull();
        result.ClassName.Should().Be("To├ín 12A1");
        result.ImageUrl.Should().Be("https://example.com/image.jpg");
        result.Subject.SubjectId.Should().Be(subjectId);
        result.Subject.SubjectName.Should().Be("To├ín Hß╗ìc");
        result.GradeLevel.Should().Be(ClassGradeLevels.Grade12);
        result.Description.Should().Be("Lß╗¢p chuy├¬n to├ín");
        result.Status.Should().Be("Active");

        result.Settings.RequireStudentApproval.Should().BeTrue();
        result.Settings.AllowStudentLeave.Should().BeFalse();
        result.Settings.AllowStudentViewGrades.Should().BeTrue();
        result.Settings.AllowFeedActivity.Should().BeTrue();

        _classRepositoryMock.Verify(x => x.AddAsync(
            It.Is<ClassEntity>(c =>
                c.TeacherId == teacherId &&
                c.SubjectId == subjectId &&
                c.ClassName == "To├ín 12A1" &&
                c.FeeType == "Free" &&
                c.FeeAmount == 0m &&
                c.ClassSettings != null &&
                c.ClassSettings.RequireStudentApproval == true),
            It.IsAny<CancellationToken>()), Times.Once);

        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);

        var log = GetSingleLogState(LogLevel.Information);
        log["ClassId"].Should().Be(result.ClassId);
        log["TeacherId"].Should().Be(teacherId);
        log["SubjectId"].Should().Be(subjectId);
        log["GradeLevel"].Should().Be(ClassGradeLevels.Grade12);
        log["HasImage"].Should().Be(true);
        log["RequireStudentApproval"].Should().Be(true);
        log["AllowStudentLeave"].Should().Be(false);
        log["AllowStudentViewGrades"].Should().Be(true);
        log["AllowFeedActivity"].Should().Be(true);
        log.Values.Should().NotContain("Toán 12A1");
        log.Values.Should().NotContain("Lớp chuyên toán");
        log.Values.Should().NotContain("https://example.com/image.jpg");
    }

    [Fact]
    public async Task CreateClassAsync_TeacherIdMustBeResolvedFromCurrentUser_NotFromRequest()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var actualTeacherId = Guid.NewGuid();
        var subjectId = Guid.NewGuid();
        var currentUser = MockCurrentUser.CreateAuthenticated(userId).Object;

        var teacherProfile = new TeacherProfile
        {
            TeacherId = actualTeacherId,
            UserId = userId
        };

        var subject = new Subject { SubjectId = subjectId, SubjectName = "V─ân" };

        _userRepositoryMock
            .Setup(x => x.GetTeacherProfileByUserIdAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(teacherProfile);

        _subjectRepositoryMock
            .Setup(x => x.GetByIdAsync(subjectId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(subject);

        var input = new CreateClassInput(
            ClassName: "V─ân 10",
            ImageUrl: null,
            SubjectId: subjectId,
            GradeLevel: ClassGradeLevels.Grade10);

        var sut = CreateSut(currentUser);

        // Act
        await sut.CreateClassAsync(input);

        // Assert
        _classRepositoryMock.Verify(x => x.AddAsync(
            It.Is<ClassEntity>(c => c.TeacherId == actualTeacherId),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task CreateClassAsync_MissingTeacherProfile_ShouldThrowNotFoundException()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var currentUser = MockCurrentUser.CreateAuthenticated(userId).Object;

        _userRepositoryMock
            .Setup(x => x.GetTeacherProfileByUserIdAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((TeacherProfile?)null);

        _userRepositoryMock
            .Setup(x => x.GetByIdWithProfilesAsync(userId, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new User { UserId = userId, Role = new Role { RoleName = "Teacher" } });

        var input = new CreateClassInput(
            ClassName: "L├╜ 11",
            ImageUrl: null,
            SubjectId: Guid.NewGuid(),
            GradeLevel: ClassGradeLevels.Grade11);

        var sut = CreateSut(currentUser);

        // Act
        var act = async () => await sut.CreateClassAsync(input);

        // Assert
        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task CreateClassAsync_MissingSubject_ShouldThrowNotFoundException()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var missingSubjectId = Guid.NewGuid();
        var currentUser = MockCurrentUser.CreateAuthenticated(userId).Object;

        _userRepositoryMock
            .Setup(x => x.GetTeacherProfileByUserIdAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TeacherProfile { TeacherId = teacherId, UserId = userId });

        _subjectRepositoryMock
            .Setup(x => x.GetByIdAsync(missingSubjectId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((Subject?)null);

        var input = new CreateClassInput(
            ClassName: "H├│a 12",
            ImageUrl: null,
            SubjectId: missingSubjectId,
            GradeLevel: ClassGradeLevels.Grade12);

        var sut = CreateSut(currentUser);

        // Act
        var act = async () => await sut.CreateClassAsync(input);

        // Assert
        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task CreateClassAsync_NonTeacherRole_ShouldThrowForbiddenException()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var currentUser = MockCurrentUser.CreateAuthenticated(userId).Object;

        _userRepositoryMock
            .Setup(x => x.GetTeacherProfileByUserIdAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((TeacherProfile?)null);

        _userRepositoryMock
            .Setup(x => x.GetByIdWithProfilesAsync(userId, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new User { UserId = userId, Role = new Role { RoleName = "Student" } });

        var input = new CreateClassInput(
            ClassName: "Sß╗¡ 10",
            ImageUrl: null,
            SubjectId: Guid.NewGuid(),
            GradeLevel: ClassGradeLevels.Grade10);

        var sut = CreateSut(currentUser);

        // Act
        var act = async () => await sut.CreateClassAsync(input);

        // Assert
        await act.Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task CreateClassAsync_UnauthenticatedUser_ShouldThrowUnauthorizedException()
    {
        // Arrange
        var currentUser = MockCurrentUser.CreateAnonymous().Object;

        var input = new CreateClassInput(
            ClassName: "─Éß╗ïa 10",
            ImageUrl: null,
            SubjectId: Guid.NewGuid(),
            GradeLevel: ClassGradeLevels.Grade10);

        var sut = CreateSut(currentUser);

        // Act
        var act = async () => await sut.CreateClassAsync(input);

        // Assert
        await act.Should().ThrowAsync<UnauthorizedException>();
    }

    [Fact]
    public async Task CreateClassAsync_DefaultSettingsWhenOmitted_ShouldUsePreferredDefaults()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var subjectId = Guid.NewGuid();
        var currentUser = MockCurrentUser.CreateAuthenticated(userId).Object;

        _userRepositoryMock
            .Setup(x => x.GetTeacherProfileByUserIdAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TeacherProfile { TeacherId = teacherId, UserId = userId });

        _subjectRepositoryMock
            .Setup(x => x.GetByIdAsync(subjectId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Subject { SubjectId = subjectId, SubjectName = "Sinh Hß╗ìc" });

        var input = new CreateClassInput(
            ClassName: "Sinh 12",
            ImageUrl: null,
            SubjectId: subjectId,
            GradeLevel: ClassGradeLevels.Grade12,
            Settings: null);

        var sut = CreateSut(currentUser);

        // Act
        var result = await sut.CreateClassAsync(input);

        // Assert
        result.Settings.RequireStudentApproval.Should().BeFalse();
        result.Settings.AllowStudentLeave.Should().BeTrue();
        result.Settings.AllowStudentViewGrades.Should().BeFalse();
        result.Settings.AllowFeedActivity.Should().BeTrue();
    }

    [Fact]
    public async Task UploadClassImageAsync_TeacherUploadsValidImage_ShouldReturnPublicUrlWithoutPhysicalDiskPath()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var currentUser = MockCurrentUser.CreateAuthenticated(userId).Object;

        _userRepositoryMock
            .Setup(x => x.GetTeacherProfileByUserIdAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TeacherProfile { TeacherId = teacherId, UserId = userId });

        const string expectedPublicUrl = "http://localhost:8080/uploads/classes/a1b2c3d4.jpg";

        _fileStorageMock
            .Setup(x => x.UploadAsync(It.IsAny<Stream>(), "test.jpg", "image/jpeg", "classes", It.IsAny<CancellationToken>()))
            .ReturnsAsync(expectedPublicUrl);

        using var stream = new MemoryStream(new byte[] { 0xFF, 0xD8, 0xFF, 0xE0 });
        var input = new UploadClassImageInput(stream, "test.jpg", "image/jpeg");

        var sut = CreateSut(currentUser);

        // Act
        var result = await sut.UploadClassImageAsync(input);

        // Assert
        result.Should().NotBeNull();
        result.ImageUrl.Should().Be(expectedPublicUrl);
        result.ImageUrl.Should().NotContain(@"C:\");
        result.ImageUrl.Should().NotContain(@"D:\");

        _fileStorageMock.Verify(x => x.UploadAsync(
            It.IsAny<Stream>(),
            "test.jpg",
            "image/jpeg",
            "classes",
            It.IsAny<CancellationToken>()), Times.Once);

        var log = GetSingleLogState(LogLevel.Information);
        log["TeacherId"].Should().Be(teacherId);
        log["SizeBytes"].Should().Be(4L);
        log["ImageFormat"]!.ToString().Should().Be("Jpeg");
        log["ImagePath"].Should().Be("/uploads/classes/a1b2c3d4.jpg");
        log.Values.Should().NotContain("test.jpg");
        log.Values.Should().NotContain(expectedPublicUrl);
    }

    [Fact]
    public async Task UploadClassImageAsync_OversizedImage_ShouldThrowBadRequestException()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var currentUser = MockCurrentUser.CreateAuthenticated(userId).Object;

        _userRepositoryMock
            .Setup(x => x.GetTeacherProfileByUserIdAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TeacherProfile { TeacherId = teacherId, UserId = userId });

        var oversizedStreamMock = new Mock<Stream>();
        oversizedStreamMock.Setup(s => s.CanRead).Returns(true);
        oversizedStreamMock.Setup(s => s.CanSeek).Returns(true);
        oversizedStreamMock.Setup(s => s.Length).Returns(6 * 1024 * 1024); // 6 MB > 5 MB

        var input = new UploadClassImageInput(oversizedStreamMock.Object, "large.png", "image/png");

        var sut = CreateSut(currentUser);

        // Act
        var act = async () => await sut.UploadClassImageAsync(input);

        // Assert
        await act.Should().ThrowAsync<BadRequestException>().WithMessage("*5 MB*");
    }

    [Fact]
    public async Task UploadClassImageAsync_FakeImageWithAllowedDeclarations_ShouldRejectBeforeStorage()
    {
        var userId = Guid.NewGuid();
        var currentUser = MockCurrentUser.CreateAuthenticated(userId).Object;

        _userRepositoryMock
            .Setup(x => x.GetTeacherProfileByUserIdAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TeacherProfile { TeacherId = Guid.NewGuid(), UserId = userId });

        using var stream = new MemoryStream("not an image"u8.ToArray());
        var sut = CreateSut(currentUser);

        var act = async () => await sut.UploadClassImageAsync(
            new UploadClassImageInput(stream, "fake.jpg", "image/jpeg"));

        await act.Should().ThrowAsync<BadRequestException>().WithMessage("*content must match*");
        _fileStorageMock.Verify(
            x => x.UploadAsync(
                It.IsAny<Stream>(),
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task UploadClassImageAsync_SignatureDoesNotMatchDeclaredType_ShouldReject()
    {
        var userId = Guid.NewGuid();
        var currentUser = MockCurrentUser.CreateAuthenticated(userId).Object;

        _userRepositoryMock
            .Setup(x => x.GetTeacherProfileByUserIdAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TeacherProfile { TeacherId = Guid.NewGuid(), UserId = userId });

        using var stream = new MemoryStream(
            new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A });
        var sut = CreateSut(currentUser);

        var act = async () => await sut.UploadClassImageAsync(
            new UploadClassImageInput(stream, "fake.jpg", "image/jpeg"));

        await act.Should().ThrowAsync<BadRequestException>().WithMessage("*content must match*");
    }

    [Fact]
    public async Task UploadClassImageAsync_NonTeacherRole_ShouldThrowForbiddenException()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var currentUser = MockCurrentUser.CreateAuthenticated(userId).Object;

        _userRepositoryMock
            .Setup(x => x.GetTeacherProfileByUserIdAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((TeacherProfile?)null);

        _userRepositoryMock
            .Setup(x => x.GetByIdWithProfilesAsync(userId, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new User { UserId = userId, Role = new Role { RoleName = "Student" } });

        using var stream = new MemoryStream(new byte[] { 1, 2, 3 });
        var input = new UploadClassImageInput(stream, "test.jpg", "image/jpeg");

        var sut = CreateSut(currentUser);

        // Act
        var act = async () => await sut.UploadClassImageAsync(input);

        // Assert
        await act.Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task UploadClassImageAsync_UnauthenticatedUser_ShouldThrowUnauthorizedException()
    {
        // Arrange
        var currentUser = MockCurrentUser.CreateAnonymous().Object;

        using var stream = new MemoryStream(new byte[] { 1, 2, 3 });
        var input = new UploadClassImageInput(stream, "test.jpg", "image/jpeg");

        var sut = CreateSut(currentUser);

        // Act
        var act = async () => await sut.UploadClassImageAsync(input);

        // Assert
        await act.Should().ThrowAsync<UnauthorizedException>();
    }

    [Fact]
    public async Task GetStudentClassOverview_Unauthenticated_ThrowsUnauthorized()
    {
        var sut = CreateSut(MockCurrentUser.CreateAnonymous().Object);

        var act = () => sut.GetStudentClassOverviewAsync(new GetStudentClassOverviewInput(null));

        await act.Should().ThrowAsync<UnauthorizedException>();
    }

    [Fact]
    public async Task GetStudentClassOverview_TeacherWithoutStudentProfile_ThrowsForbidden()
    {
        var userId = Guid.NewGuid();
        _userRepositoryMock
            .Setup(x => x.GetByIdWithProfilesAsync(userId, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new User
            {
                UserId = userId,
                FullName = "Teacher",
                Email = "teacher@test.com",
                StudentProfile = null,
                TeacherProfile = new TeacherProfile { TeacherId = Guid.NewGuid(), UserId = userId }
            });

        var sut = CreateSut(MockCurrentUser.CreateAuthenticated(userId).Object);

        var act = () => sut.GetStudentClassOverviewAsync(new GetStudentClassOverviewInput(null));

        await act.Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task GetStudentClassOverview_NoEnrollments_ReturnsEmpty()
    {
        var userId = Guid.NewGuid();
        var studentId = Guid.NewGuid();
        SetupStudentUser(userId, studentId);
        _classRepositoryMock
            .Setup(x => x.GetActiveEnrollmentsForStudentAsync(studentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        var sut = CreateSut(MockCurrentUser.CreateAuthenticated(userId).Object);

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
        SetupStudentUser(userId, studentId);

        _classRepositoryMock
            .Setup(x => x.GetActiveEnrollmentsForStudentAsync(studentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                CreateEnrollment(classA, studentId, "Toán 9A", "Toán", "9", "Nguyễn Lan", DateTime.UtcNow.AddDays(-30)),
                CreateEnrollment(classB, studentId, "Anh giao tiếp ĐH", "Anh", "University", "Nguyễn Lan", DateTime.UtcNow.AddDays(-10))
            ]);

        var sut = CreateSut(MockCurrentUser.CreateAuthenticated(userId).Object);

        var result = await sut.GetStudentClassOverviewAsync(new GetStudentClassOverviewInput(null));

        result.SelectedClassId.Should().Be(classA);
        result.Classes.Should().HaveCount(2);
        result.Overview.Should().NotBeNull();
        result.Overview!.ClassName.Should().Be("Toán 9A");
        result.Overview.GradeLevel.Should().Be("9");
        result.Overview.TeacherDisplayName.Should().Be("Nguyễn Lan");
        result.Overview.Kpis.Grades.Available.Should().BeFalse();
    }

    [Fact]
    public async Task GetStudentClassOverview_WithClassId_SelectsRequestedClass()
    {
        var userId = Guid.NewGuid();
        var studentId = Guid.NewGuid();
        var classA = Guid.NewGuid();
        var classB = Guid.NewGuid();
        SetupStudentUser(userId, studentId);

        _classRepositoryMock
            .Setup(x => x.GetActiveEnrollmentsForStudentAsync(studentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                CreateEnrollment(classA, studentId, "Toán 9A", "Toán", "9", "Nguyễn Lan", DateTime.UtcNow.AddDays(-30)),
                CreateEnrollment(classB, studentId, "Anh giao tiếp ĐH", "Anh", "University", "Nguyễn Lan", DateTime.UtcNow.AddDays(-10))
            ]);

        var sut = CreateSut(MockCurrentUser.CreateAuthenticated(userId).Object);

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
        SetupStudentUser(userId, studentId);

        _classRepositoryMock
            .Setup(x => x.GetActiveEnrollmentsForStudentAsync(studentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                CreateEnrollment(classA, studentId, "Toán 9A", "Toán", "9", "Nguyễn Lan", DateTime.UtcNow)
            ]);

        var sut = CreateSut(MockCurrentUser.CreateAuthenticated(userId).Object);

        var act = () => sut.GetStudentClassOverviewAsync(new GetStudentClassOverviewInput(Guid.NewGuid()));

        await act.Should().ThrowAsync<NotFoundException>();
    }

    private void SetupStudentUser(Guid userId, Guid studentId)
    {
        _userRepositoryMock
            .Setup(x => x.GetByIdWithProfilesAsync(userId, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new User
            {
                UserId = userId,
                FullName = "Minh Anh",
                Email = "student@test.com",
                StudentProfile = new StudentProfile { StudentId = studentId, UserId = userId }
            });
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

    private IReadOnlyDictionary<string, object?> GetSingleLogState(LogLevel level)
    {
        var invocation = _loggerMock.Invocations.Single(call =>
            call.Method.Name == nameof(ILogger.Log) &&
            call.Arguments[0] is LogLevel actualLevel &&
            actualLevel == level);

        return ((IEnumerable<KeyValuePair<string, object?>>)invocation.Arguments[2])
            .ToDictionary(item => item.Key, item => item.Value);
    }
}
