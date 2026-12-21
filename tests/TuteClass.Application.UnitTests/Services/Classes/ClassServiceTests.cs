using FluentAssertions;
using FluentValidation;
using Microsoft.Extensions.Logging;
using Moq;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.Classes;
using TuteClass.Application.Services.Classes.Models;
using TuteClass.Application.Services.Classes.Validators;
using TuteClass.Application.Services.Communication;
using TuteClass.Application.UnitTests.TestHelpers;
using TuteClass.Domain.Entities.Classes;
using TuteClass.Domain.Entities.Subjects;
using TuteClass.Domain.Entities.Users;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.UnitTests.Services.Classes;

public sealed class ClassServiceTests
{
    [Fact]
    public void CountAttendance_RespectsJoinAndLeaveWindowsAndUnmarkedSessions()
    {
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var third = Guid.NewGuid();
        var fourth = Guid.NewGuid();
        var active = Guid.NewGuid();
        var left = Guid.NewGuid();
        var pending = Guid.NewGuid();
        var day = new DateTime(2026, 9, 20, 0, 0, 0, DateTimeKind.Utc);
        var facts = new ClassAttendanceFactsDto(
            [new(first, day, day.AddHours(1)), new(second, day.AddDays(1), day.AddDays(1).AddHours(1)),
             new(third, day.AddDays(2), day.AddDays(2).AddHours(1)),
             new(fourth, day.AddDays(3), day.AddDays(3).AddHours(1))],
            [new(active, second), new(left, first), new(left, third)]);
        var result = ClassService.CountAttendance(
            [new ClassStudent { StudentId = active, Status = "Active", JoinedAt = day.AddHours(2) },
             new ClassStudent { StudentId = left, Status = "Left", JoinedAt = day.AddHours(-1),
                 UpdatedAt = day.AddDays(2).AddMinutes(-1) },
             new ClassStudent { StudentId = pending, Status = "Pending", JoinedAt = day.AddHours(-1) }],
            facts);

        result[active].Should().Be(new ClassStudentAttendanceCountsDto(1, 3));
        result[left].Should().Be(new ClassStudentAttendanceCountsDto(1, 2));
        result[pending].Should().Be(new ClassStudentAttendanceCountsDto(0, 0));
    }

    [Fact]
    public void CountAttendance_ReturningStudent_KeepsOldSessionsAndSkipsTimeAway()
    {
        var studentId = Guid.NewGuid();
        var before = Guid.NewGuid();
        var away = Guid.NewGuid();
        var after = Guid.NewGuid();
        var day = new DateTime(2026, 9, 20, 0, 0, 0, DateTimeKind.Utc);
        var facts = new ClassAttendanceFactsDto(
            [new(before, day, day.AddHours(1)), new(away, day.AddDays(1), day.AddDays(1).AddHours(1)),
             new(after, day.AddDays(3), day.AddDays(3).AddHours(1))],
            [new(studentId, before)],
            [new(studentId, before)]);

        var result = ClassService.CountAttendance(
            [new ClassStudent { StudentId = studentId, Status = "Active", JoinedAt = day.AddHours(-1),
                TuitionStartDate = new DateOnly(2026, 9, 22) }],
            facts);

        result[studentId].Should().Be(new ClassStudentAttendanceCountsDto(1, 2));
    }

    private static ClassAttendanceFactsDto AttendanceFacts(Guid studentId, int present, int completed)
    {
        var start = DateTime.UtcNow.AddDays(-1);
        var sessions = Enumerable.Range(0, completed)
            .Select(_ => new CompletedAttendanceSessionDto(Guid.NewGuid(), start, start.AddHours(1)))
            .ToList();
        return new(sessions, sessions.Take(present)
            .Select(session => new PresentAttendancePairDto(studentId, session.SessionId)).ToList());
    }

    private readonly Mock<IClassRepository> _classRepositoryMock = new();
    private readonly Mock<ISubjectRepository> _subjectRepositoryMock = new();
    private readonly Mock<IUserRepository> _userRepositoryMock = new();
    private readonly Mock<IUnitOfWork> _unitOfWorkMock = new();
    private readonly Mock<IFileStorage> _fileStorageMock = new();
    private readonly Mock<ISecureTokenGenerator> _tokenGeneratorMock = new();
    private readonly Mock<IAuthLinkBuilder> _authLinkBuilderMock = new();
    private readonly Mock<IDateTime> _dateTimeMock = new();
    private readonly Mock<ILogger<ClassService>> _loggerMock = new();
    private readonly CreateClassInputValidator _validator = new();
    private readonly UploadClassImageInputValidator _uploadImageValidator = new();
    private readonly GenerateClassInvitationValidator _generateInvitationValidator =
        new(Mock.Of<IDateTime>(x => x.UtcNow == new DateTime(2026, 8, 11, 0, 0, 0, DateTimeKind.Utc)));
    private readonly UpdateClassInvitationValidator _updateInvitationValidator =
        new(Mock.Of<IDateTime>(x => x.UtcNow == new DateTime(2026, 8, 11, 0, 0, 0, DateTimeKind.Utc)));

    private readonly UpdateClassSettingsInputValidator _updateClassSettingsValidator = new();

    private ClassService CreateSut(
        ICurrentUser currentUser,
        ICommunicationService? communication = null,
        TuteClass.Application.Services.Analytics.IStudentAssessmentService? studentAssessmentService = null,
        INotificationOutboxWriter? notificationOutboxWriter = null)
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
            _generateInvitationValidator,
            _updateInvitationValidator,
            new JoinClassInputValidator(),
            new CreateClassNoteInputValidator(),
            new UpdateClassNoteInputValidator(),
            new CreateClassTodoInputValidator(),
            new UpdateClassTodoInputValidator(),
            _updateClassSettingsValidator,
            new ChangeStudentClassInputValidator(),
            _tokenGeneratorMock.Object,
            _authLinkBuilderMock.Object,
            _dateTimeMock.Object,
            _loggerMock.Object,
            notificationOutboxWriter ?? Mock.Of<INotificationOutboxWriter>(),
            communication ?? CreateChatMock().Object,
            studentAssessmentService: studentAssessmentService);
    }

    [Fact]
    public async Task GetCreateClassOptionsAsync_Teacher_ShouldMapSubjectsAndControlledGradeLevels()
    {
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var mathId = Guid.NewGuid();
        var literatureId = Guid.NewGuid();
        var currentUser = MockCurrentUser.CreateAuthenticated(userId).Object;

        _userRepositoryMock
            .Setup(x => x.GetTeacherProfileByUserIdAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TeacherProfile { TeacherId = teacherId, UserId = userId });
        _subjectRepositoryMock
            .Setup(x => x.GetAllActiveAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                new Subject { SubjectId = mathId, SubjectName = "Toán" },
                new Subject { SubjectId = literatureId, SubjectName = "Ngữ văn" }
            ]);

        var result = await CreateSut(currentUser).GetCreateClassOptionsAsync();

        result.Subjects.Should().Equal(
            new SubjectOptionDto(mathId, "Toán"),
            new SubjectOptionDto(literatureId, "Ngữ văn"));

        result.GradeLevels.Select(option => option.Value).Should().Equal(
            "Grade6",
            "Grade7",
            "Grade8",
            "Grade9",
            "Grade10",
            "Grade11",
            "Grade12",
            "University",
            "College",
            "Other");
        result.GradeLevels.Select(option => option.Value).Should().OnlyHaveUniqueItems();
        result.GradeLevels.ToDictionary(option => option.Value, option => option.Label)
            .Should().BeEquivalentTo(new Dictionary<string, string>
            {
                ["Grade6"] = "6",
                ["Grade7"] = "7",
                ["Grade8"] = "8",
                ["Grade9"] = "9",
                ["Grade10"] = "10",
                ["Grade11"] = "11",
                ["Grade12"] = "12",
                ["University"] = "Đại học",
                ["College"] = "Cao đẳng",
                ["Other"] = "Khác"
            });

        _subjectRepositoryMock.Verify(
            repository => repository.GetAllActiveAsync(It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task GetMyClasses_Teacher_ReturnsOwnedClasses()
    {
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var classId = Guid.Parse("a3b53a6f-749a-4dfe-9436-1e7225529ff1");
        var currentUser = MockCurrentUser.CreateAuthenticated(userId).Object;

        _userRepositoryMock
            .Setup(x => x.GetTeacherProfileByUserIdAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TeacherProfile { TeacherId = teacherId, UserId = userId });
        _classRepositoryMock
            .Setup(x => x.GetOwnedClassesWithStudentCountsAsync(teacherId, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                new TeacherClassMineDto(classId, "Lớp Toán 9A", 2, 1, null, "Active")
            ]);

        var result = await CreateSut(currentUser).GetMyClassesAsync();

        result.Should().HaveCount(1);
        result[0].ClassId.Should().Be(classId);
        result[0].ClassName.Should().Be("Lớp Toán 9A");
        result[0].StudentCount.Should().Be(2);
        result[0].ImageUrl.Should().BeNull();
        result[0].Status.Should().Be("Active");
    }

    [Fact]
    public async Task GetMyClasses_TeacherWithNoClasses_ReturnsEmpty()
    {
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var currentUser = MockCurrentUser.CreateAuthenticated(userId).Object;

        _userRepositoryMock
            .Setup(x => x.GetTeacherProfileByUserIdAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TeacherProfile { TeacherId = teacherId, UserId = userId });
        _classRepositoryMock
            .Setup(x => x.GetOwnedClassesWithStudentCountsAsync(teacherId, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        var result = await CreateSut(currentUser).GetMyClassesAsync();

        result.Should().BeEmpty();
    }

    [Fact]
    public async Task GetMyClasses_WithStatusActive_PassesActiveToRepository()
    {
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var classId = Guid.NewGuid();
        var currentUser = MockCurrentUser.CreateAuthenticated(userId).Object;

        _userRepositoryMock
            .Setup(x => x.GetTeacherProfileByUserIdAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TeacherProfile { TeacherId = teacherId, UserId = userId });
        _classRepositoryMock
            .Setup(x => x.GetOwnedClassesWithStudentCountsAsync(teacherId, "Active", It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                new TeacherClassMineDto(classId, "Lớp Active", 5, 0, null, "Active")
            ]);

        var result = await CreateSut(currentUser).GetMyClassesAsync("Active");

        result.Should().HaveCount(1);
        result[0].Status.Should().Be("Active");
        _classRepositoryMock.Verify(x => x.GetOwnedClassesWithStudentCountsAsync(teacherId, "Active", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task GetMyClasses_WithStatusCompleted_PassesCompletedToRepository()
    {
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var classId = Guid.NewGuid();
        var currentUser = MockCurrentUser.CreateAuthenticated(userId).Object;

        _userRepositoryMock
            .Setup(x => x.GetTeacherProfileByUserIdAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TeacherProfile { TeacherId = teacherId, UserId = userId });
        _classRepositoryMock
            .Setup(x => x.GetOwnedClassesWithStudentCountsAsync(teacherId, "Completed", It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                new TeacherClassMineDto(classId, "Lớp Completed", 10, 0, null, "Completed")
            ]);

        var result = await CreateSut(currentUser).GetMyClassesAsync("Completed");

        result.Should().HaveCount(1);
        result[0].Status.Should().Be("Completed");
        _classRepositoryMock.Verify(x => x.GetOwnedClassesWithStudentCountsAsync(teacherId, "Completed", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("Draft")]
    [InlineData("Archived")]
    [InlineData("All")]
    [InlineData("123")]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("active")]
    [InlineData("completed")]
    public async Task GetMyClasses_WithInvalidStatus_ThrowsBadRequestException(string invalidStatus)
    {
        var userId = Guid.NewGuid();
        var currentUser = MockCurrentUser.CreateAuthenticated(userId).Object;

        var act = () => CreateSut(currentUser).GetMyClassesAsync(invalidStatus);

        await act.Should().ThrowAsync<BadRequestException>()
            .WithMessage("Status filter must be Active, Completed or Cancelled.");
    }

    [Fact]
    public async Task GetMyClasses_Student_ThrowsForbidden()
    {
        var userId = Guid.NewGuid();
        var currentUser = MockCurrentUser.CreateAuthenticated(userId).Object;

        _userRepositoryMock
            .Setup(x => x.GetTeacherProfileByUserIdAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((TeacherProfile?)null);
        _userRepositoryMock
            .Setup(x => x.GetByIdWithProfilesAsync(userId, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new User
            {
                UserId = userId,
                FullName = "Student",
                Email = "s@test.com",
                Role = new Role { RoleId = 2, RoleName = RoleNames.Student },
                StudentProfile = new StudentProfile { StudentId = Guid.NewGuid(), UserId = userId }
            });

        var act = () => CreateSut(currentUser).GetMyClassesAsync();

        await act.Should().ThrowAsync<ForbiddenException>()
            .WithMessage("Only teachers are authorized to view their classes.");
    }

    [Fact]
    public async Task GetClassNotes_ActiveStudent_ReturnsNotes()
    {
        var userId = Guid.NewGuid();
        var studentId = Guid.NewGuid();
        var classId = Guid.NewGuid();
        var noteId = Guid.NewGuid();
        _dateTimeMock.Setup(x => x.UtcNow).Returns(new DateTime(2026, 8, 13, 0, 0, 0, DateTimeKind.Utc));

        _userRepositoryMock
            .Setup(x => x.GetByIdWithProfilesAsync(userId, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new User
            {
                UserId = userId,
                StudentProfile = new StudentProfile { StudentId = studentId, UserId = userId }
            });
        _classRepositoryMock
            .Setup(x => x.GetByIdAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ClassEntity { ClassId = classId, TeacherId = Guid.NewGuid() });
        _classRepositoryMock
            .Setup(x => x.ActiveEnrollmentExistsAsync(classId, studentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        _classRepositoryMock
            .Setup(x => x.GetNotesForClassAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                new ClassNote
                {
                    ClassNoteId = noteId,
                    ClassId = classId,
                    Content = "Luôn làm bài tập trước khi đến lớp.",
                    CreatedByUserId = Guid.NewGuid(),
                    CreatedAt = new DateTime(2026, 8, 1, 0, 0, 0, DateTimeKind.Utc)
                }
            ]);

        var result = await CreateSut(MockCurrentUser.CreateAuthenticated(userId).Object)
            .GetClassNotesAsync(classId);

        result.Should().ContainSingle();
        result[0].NoteId.Should().Be(noteId);
        result[0].Content.Should().Contain("bài tập");
    }

    [Fact]
    public async Task CreateClassNote_Student_ThrowsForbidden()
    {
        var userId = Guid.NewGuid();
        var classId = Guid.NewGuid();

        _userRepositoryMock
            .Setup(x => x.GetByIdWithProfilesAsync(userId, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new User
            {
                UserId = userId,
                StudentProfile = new StudentProfile { StudentId = Guid.NewGuid(), UserId = userId },
                TeacherProfile = null
            });

        var act = () => CreateSut(MockCurrentUser.CreateAuthenticated(userId).Object)
            .CreateClassNoteAsync(classId, new CreateClassNoteInput("Rule"));

        await act.Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task CreateClassNote_TeacherOwns_CreatesNote()
    {
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var classId = Guid.NewGuid();
        var now = new DateTime(2026, 8, 13, 12, 0, 0, DateTimeKind.Utc);
        _dateTimeMock.Setup(x => x.UtcNow).Returns(now);

        SetupTeacherUser(userId, teacherId);
        _classRepositoryMock
            .Setup(x => x.GetByIdAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ClassEntity { ClassId = classId, TeacherId = teacherId });

        ClassNote? added = null;
        _classRepositoryMock
            .Setup(x => x.AddNoteAsync(It.IsAny<ClassNote>(), It.IsAny<CancellationToken>()))
            .Callback<ClassNote, CancellationToken>((n, _) => added = n)
            .Returns(Task.CompletedTask);

        var result = await CreateSut(MockCurrentUser.CreateAuthenticated(userId).Object)
            .CreateClassNoteAsync(classId, new CreateClassNoteInput("  Nội quy lớp  "));

        result.Content.Should().Be("Nội quy lớp");
        added.Should().NotBeNull();
        added!.CreatedByUserId.Should().Be(userId);
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task DeleteClassNote_TeacherOwns_RemovesNote()
    {
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var classId = Guid.NewGuid();
        var noteId = Guid.NewGuid();
        var note = new ClassNote { ClassNoteId = noteId, ClassId = classId, Content = "x" };

        SetupTeacherUser(userId, teacherId);
        _classRepositoryMock
            .Setup(x => x.GetByIdAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ClassEntity { ClassId = classId, TeacherId = teacherId });
        _classRepositoryMock
            .Setup(x => x.GetNoteAsync(classId, noteId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(note);

        await CreateSut(MockCurrentUser.CreateAuthenticated(userId).Object)
            .DeleteClassNoteAsync(classId, noteId);

        _classRepositoryMock.Verify(x => x.RemoveNote(note), Times.Once);
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task GetClassTodos_ReturnsOnlyCallerTodos()
    {
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var classId = Guid.NewGuid();
        var todoId = Guid.NewGuid();

        SetupTeacherUser(userId, teacherId);
        _classRepositoryMock
            .Setup(x => x.GetByIdAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ClassEntity { ClassId = classId, TeacherId = teacherId });
        _classRepositoryMock
            .Setup(x => x.GetTodosForOwnerAsync(classId, userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                new ClassTodo
                {
                    ClassTodoId = todoId,
                    ClassId = classId,
                    OwnerUserId = userId,
                    Title = "Chấm bài",
                    IsCompleted = false,
                    CreatedAt = DateTime.UtcNow
                }
            ]);

        var result = await CreateSut(MockCurrentUser.CreateAuthenticated(userId).Object)
            .GetClassTodosAsync(classId);

        result.Should().ContainSingle(t => t.TodoId == todoId && t.Title == "Chấm bài");
    }

    [Fact]
    public async Task UpdateClassTodo_OtherOwnersTodo_ThrowsNotFound()
    {
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var classId = Guid.NewGuid();
        var todoId = Guid.NewGuid();

        SetupTeacherUser(userId, teacherId);
        _classRepositoryMock
            .Setup(x => x.GetByIdAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ClassEntity { ClassId = classId, TeacherId = teacherId });
        _classRepositoryMock
            .Setup(x => x.GetTodoAsync(classId, todoId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ClassTodo
            {
                ClassTodoId = todoId,
                ClassId = classId,
                OwnerUserId = Guid.NewGuid(),
                Title = "Not mine"
            });

        var act = () => CreateSut(MockCurrentUser.CreateAuthenticated(userId).Object)
            .UpdateClassTodoAsync(classId, todoId, new UpdateClassTodoInput("x", false, null));

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task GetClassNotes_NonParticipant_ThrowsForbidden()
    {
        var userId = Guid.NewGuid();
        var classId = Guid.NewGuid();

        _userRepositoryMock
            .Setup(x => x.GetByIdWithProfilesAsync(userId, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new User
            {
                UserId = userId,
                StudentProfile = new StudentProfile { StudentId = Guid.NewGuid(), UserId = userId }
            });
        _classRepositoryMock
            .Setup(x => x.GetByIdAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ClassEntity { ClassId = classId, TeacherId = Guid.NewGuid() });
        _classRepositoryMock
            .Setup(x => x.ActiveEnrollmentExistsAsync(classId, It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        var act = () => CreateSut(MockCurrentUser.CreateAuthenticated(userId).Object)
            .GetClassNotesAsync(classId);

        await act.Should().ThrowAsync<ForbiddenException>()
            .WithMessage("You do not have access to this class.");
    }

    [Fact]
    public async Task CreateClassAsync_ContractGradeLevel_ShouldPersistExistingStorageValue()
    {
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var subjectId = Guid.NewGuid();
        var currentUser = MockCurrentUser.CreateAuthenticated(userId).Object;

        _userRepositoryMock
            .Setup(x => x.GetTeacherProfileByUserIdAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TeacherProfile { TeacherId = teacherId, UserId = userId });
        _subjectRepositoryMock
            .Setup(x => x.GetByIdAsync(subjectId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Subject { SubjectId = subjectId, SubjectName = "Toán" });

        var result = await CreateSut(currentUser).CreateClassAsync(new CreateClassInput(
            ClassName: "Toán 12",
            ImageUrl: null,
            SubjectId: subjectId,
            GradeLevel: "Grade12"));

        result.GradeLevel.Should().Be(ClassGradeLevels.Grade12);
        _classRepositoryMock.Verify(repository => repository.AddAsync(
            It.Is<ClassEntity>(classEntity => classEntity.GradeLevel == ClassGradeLevels.Grade12),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task CreateClassAsync_DuplicateNormalizedNameForSameTeacher_ShouldReturnConflictAndLogSafely()
    {
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var subjectId = Guid.NewGuid();
        var currentUser = MockCurrentUser.CreateAuthenticated(userId).Object;

        _userRepositoryMock
            .Setup(x => x.GetTeacherProfileByUserIdAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TeacherProfile { TeacherId = teacherId, UserId = userId });
        _subjectRepositoryMock
            .Setup(x => x.GetByIdAsync(subjectId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Subject { SubjectId = subjectId, SubjectName = "Toán" });
        _classRepositoryMock
            .Setup(repository => repository.ExistsByTeacherAndNormalizedNameAsync(
                teacherId,
                "TOÁN 12 A1",
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        const string requestedClassName = "  toán   12 a1  ";
        var act = async () => await CreateSut(currentUser).CreateClassAsync(new CreateClassInput(
            ClassName: requestedClassName,
            ImageUrl: null,
            SubjectId: subjectId,
            GradeLevel: "Grade12"));

        var exception = await act.Should().ThrowAsync<ConflictException>();
        exception.Which.Code.Should().Be("Class.DuplicateName");
        _classRepositoryMock.Verify(
            repository => repository.AddAsync(
                It.IsAny<ClassEntity>(),
                It.IsAny<CancellationToken>()),
            Times.Never);
        _unitOfWorkMock.Verify(
            unitOfWork => unitOfWork.SaveChangesAsync(It.IsAny<CancellationToken>()),
            Times.Never);

        var warning = GetSingleLogState(LogLevel.Warning);
        warning["RequestedByUserId"].Should().Be(userId);
        warning["TeacherId"].Should().Be(teacherId);
        warning["SubjectId"].Should().Be(subjectId);
        warning["Outcome"].Should().Be("Class.DuplicateName");
        warning["ClassNameFingerprint"]!.ToString().Should().HaveLength(16);
        warning.Values.Should().NotContain(requestedClassName);
        warning.Values.Should().NotContain("TOÁN 12 A1");
    }

    [Fact]
    public async Task CreateClassAsync_SameNameOwnedByAnotherTeacher_ShouldCreateForCurrentTeacher()
    {
        var userId = Guid.NewGuid();
        var currentTeacherId = Guid.NewGuid();
        var subjectId = Guid.NewGuid();
        var currentUser = MockCurrentUser.CreateAuthenticated(userId).Object;

        _userRepositoryMock
            .Setup(x => x.GetTeacherProfileByUserIdAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TeacherProfile { TeacherId = currentTeacherId, UserId = userId });
        _subjectRepositoryMock
            .Setup(x => x.GetByIdAsync(subjectId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Subject { SubjectId = subjectId, SubjectName = "Toán" });
        _classRepositoryMock
            .Setup(repository => repository.ExistsByTeacherAndNormalizedNameAsync(
                currentTeacherId,
                "TOÁN 12 A1",
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        await CreateSut(currentUser).CreateClassAsync(new CreateClassInput(
            ClassName: "Toán 12 A1",
            ImageUrl: null,
            SubjectId: subjectId,
            GradeLevel: "Grade12"));

        _classRepositoryMock.Verify(repository => repository.AddAsync(
            It.Is<ClassEntity>(classEntity =>
                classEntity.TeacherId == currentTeacherId &&
                classEntity.NormalizedClassName == "TOÁN 12 A1"),
            It.IsAny<CancellationToken>()), Times.Once);
        _unitOfWorkMock.Verify(
            unitOfWork => unitOfWork.SaveChangesAsync(It.IsAny<CancellationToken>()),
            Times.Once);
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
            SubjectName = "Toán Học",
            NormalizedName = "toan hoc"
        };

        _userRepositoryMock
            .Setup(x => x.GetTeacherProfileByUserIdAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(teacherProfile);

        _subjectRepositoryMock
            .Setup(x => x.GetByIdAsync(subjectId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(subject);

        var input = new CreateClassInput(
            ClassName: "Toán 12A1",
            ImageUrl: "https://example.com/image.jpg",
            SubjectId: subjectId,
            GradeLevel: ClassGradeLevels.Grade12,
            Description: "Lớp chuyên toán",
            Settings: new ClassSettingsInput(
                RequireStudentApproval: true,
                AllowStudentLeave: false,
                AllowFeedActivity: true));

        var sut = CreateSut(currentUser);

        // Act
        var result = await sut.CreateClassAsync(input);

        // Assert
        result.Should().NotBeNull();
        result.ClassName.Should().Be("Toán 12A1");
        result.ImageUrl.Should().Be("https://example.com/image.jpg");
        result.Subject.SubjectId.Should().Be(subjectId);
        result.Subject.SubjectName.Should().Be("Toán Học");
        result.GradeLevel.Should().Be(ClassGradeLevels.Grade12);
        result.Description.Should().Be("Lớp chuyên toán");
        result.Status.Should().Be("Active");

        result.Settings.RequireStudentApproval.Should().BeTrue();
        result.Settings.AllowStudentLeave.Should().BeFalse();
        result.Settings.AllowFeedActivity.Should().BeTrue();
        result.Settings.SessionDurationMinutes.Should().Be(90);

        _classRepositoryMock.Verify(x => x.AddAsync(
            It.Is<ClassEntity>(c =>
                c.TeacherId == teacherId &&
                c.SubjectId == subjectId &&
                c.ClassName == "Toán 12A1" &&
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

        var subject = new Subject { SubjectId = subjectId, SubjectName = "Văn" };

        _userRepositoryMock
            .Setup(x => x.GetTeacherProfileByUserIdAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(teacherProfile);

        _subjectRepositoryMock
            .Setup(x => x.GetByIdAsync(subjectId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(subject);

        var input = new CreateClassInput(
            ClassName: "Văn 10",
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
            ClassName: "Lý 11",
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
            ClassName: "Hóa 12",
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
            ClassName: "Sử 10",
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
            ClassName: "Địa 10",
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
            .ReturnsAsync(new Subject { SubjectId = subjectId, SubjectName = "Sinh Học" });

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
    public async Task GetStudentClassOverview_InvalidStatus_ThrowsBadRequest()
    {
        var userId = Guid.NewGuid();
        var studentId = Guid.NewGuid();
        SetupStudentUser(userId, studentId);

        var sut = CreateSut(MockCurrentUser.CreateAuthenticated(userId).Object);

        var act = () => sut.GetStudentClassOverviewAsync(new GetStudentClassOverviewInput(null, "InvalidStatus"));

        var ex = await act.Should().ThrowAsync<BadRequestException>();
        ex.Which.Code.Should().Be("ClassStatus.Invalid");
    }

    [Fact]
    public async Task GetStudentClassOverview_WithStatusFilter_PassesValidatedStatusToRepository()
    {
        var userId = Guid.NewGuid();
        var studentId = Guid.NewGuid();
        var classA = Guid.NewGuid();
        SetupStudentUser(userId, studentId);

        _classRepositoryMock
            .Setup(x => x.GetActiveEnrollmentsForStudentAsync(studentId, "Active", It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                CreateEnrollment(classA, studentId, "Toán 9A", "Toán", "9", "Nguyễn Lan", DateTime.UtcNow.AddDays(-30))
            ]);
        _classRepositoryMock
            .Setup(x => x.GetAttendanceFactsAsync(
                classA, It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(AttendanceFacts(studentId, 0, 0));

        var sut = CreateSut(MockCurrentUser.CreateAuthenticated(userId).Object);

        var result = await sut.GetStudentClassOverviewAsync(new GetStudentClassOverviewInput(null, "Active"));

        result.SelectedClassId.Should().Be(classA);
        result.Classes.Should().HaveCount(1);
        _classRepositoryMock.Verify(
            x => x.GetActiveEnrollmentsForStudentAsync(studentId, "Active", It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task GetStudentClassOverview_NoEnrollments_ReturnsEmpty()
    {
        var userId = Guid.NewGuid();
        var studentId = Guid.NewGuid();
        SetupStudentUser(userId, studentId);
        _classRepositoryMock
            .Setup(x => x.GetActiveEnrollmentsForStudentAsync(studentId, null, It.IsAny<CancellationToken>()))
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
        var classA = Guid.Parse("a3b53a6f-749a-4dfe-9436-1e7225529ff1");
        var classB = Guid.Parse("3c18dbbe-422d-4a50-85d7-1391f45d7b32");
        SetupStudentUser(userId, studentId);

        _classRepositoryMock
            .Setup(x => x.GetActiveEnrollmentsForStudentAsync(studentId, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                CreateEnrollment(classA, studentId, "Toán 9A", "Toán", "9", "Nguyễn Lan", DateTime.UtcNow.AddDays(-30)),
                CreateEnrollment(classB, studentId, "Anh giao tiếp ĐH", "Anh", "University", "Nguyễn Lan", DateTime.UtcNow.AddDays(-10))
            ]);
        _classRepositoryMock
            .Setup(x => x.GetAttendanceFactsAsync(
                classA, It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(AttendanceFacts(studentId, 1, 17));

        var sut = CreateSut(MockCurrentUser.CreateAuthenticated(userId).Object);

        var result = await sut.GetStudentClassOverviewAsync(new GetStudentClassOverviewInput(null));

        result.SelectedClassId.Should().Be(classA);
        result.Classes.Should().HaveCount(2);
        result.Overview.Should().NotBeNull();
        result.Overview!.ClassName.Should().Be("Toán 9A");
        result.Overview.GradeLevel.Should().Be("9");
        result.Overview.TeacherDisplayName.Should().Be("Nguyễn Lan");
        result.Overview.Kpis.Grades.Available.Should().BeFalse();
        result.Overview.Kpis.Attendance.Available.Should().BeTrue();
        result.Overview.Kpis.Attendance.Value.Should().Be("1/17");
    }

    [Fact]
    public async Task GetStudentClassOverview_NoClassId_PrefersActiveClassOverCompleted()
    {
        var userId = Guid.NewGuid();
        var studentId = Guid.NewGuid();
        var completedClass = Guid.NewGuid();
        var activeClass = Guid.NewGuid();
        SetupStudentUser(userId, studentId);
        var completed = CreateEnrollment(completedClass, studentId, "Anh giao tiếp ĐH", "Anh", "University", "Nguyễn Lan", DateTime.UtcNow.AddDays(-30));
        completed.Class!.Status = ClassStatus.Completed.ToString();

        _classRepositoryMock
            .Setup(x => x.GetActiveEnrollmentsForStudentAsync(studentId, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                completed,
                CreateEnrollment(activeClass, studentId, "Toán 9A", "Toán", "9", "Nguyễn Lan", DateTime.UtcNow.AddDays(-10))
            ]);
        _classRepositoryMock
            .Setup(x => x.GetAttendanceFactsAsync(
                It.IsAny<Guid>(), It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(AttendanceFacts(studentId, 0, 0));

        var sut = CreateSut(MockCurrentUser.CreateAuthenticated(userId).Object);

        var result = await sut.GetStudentClassOverviewAsync(new GetStudentClassOverviewInput(null));

        result.SelectedClassId.Should().Be(activeClass);
        result.Classes.Should().HaveCount(2);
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
            .Setup(x => x.GetActiveEnrollmentsForStudentAsync(studentId, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                CreateEnrollment(classA, studentId, "Toán 9A", "Toán", "9", "Nguyễn Lan", DateTime.UtcNow.AddDays(-30)),
                CreateEnrollment(classB, studentId, "Anh giao tiếp ĐH", "Anh", "University", "Nguyễn Lan", DateTime.UtcNow.AddDays(-10))
            ]);
        _classRepositoryMock
            .Setup(x => x.GetAttendanceFactsAsync(
                classB, It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(AttendanceFacts(studentId, 0, 0));

        var sut = CreateSut(MockCurrentUser.CreateAuthenticated(userId).Object);

        var result = await sut.GetStudentClassOverviewAsync(new GetStudentClassOverviewInput(classB));

        result.SelectedClassId.Should().Be(classB);
        result.Overview!.ClassName.Should().Be("Anh giao tiếp ĐH");
        result.Overview.GradeLevel.Should().Be("University");
        result.Overview.Kpis.Attendance.Value.Should().Be("0/0");
    }

    [Fact]
    public async Task GetStudentClassOverview_UnknownClassId_ThrowsNotFound()
    {
        var userId = Guid.NewGuid();
        var studentId = Guid.NewGuid();
        var classA = Guid.NewGuid();
        SetupStudentUser(userId, studentId);

        _classRepositoryMock
            .Setup(x => x.GetActiveEnrollmentsForStudentAsync(studentId, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                CreateEnrollment(classA, studentId, "Toán 9A", "Toán", "9", "Nguyễn Lan", DateTime.UtcNow)
            ]);

        var sut = CreateSut(MockCurrentUser.CreateAuthenticated(userId).Object);

        var act = () => sut.GetStudentClassOverviewAsync(new GetStudentClassOverviewInput(Guid.NewGuid()));

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task GetClassStudents_NoStatusFilter_ListsOnlyMembersNotJoinRequests()
    {
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var classId = Guid.NewGuid();
        var memberStudent = Guid.NewGuid();
        SetupTeacherUser(userId, teacherId);
        _classRepositoryMock
            .Setup(x => x.GetByIdAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ClassEntity { ClassId = classId, TeacherId = teacherId, ClassName = "Toán 11" });
        _classRepositoryMock
            .Setup(x => x.GetEnrollmentCountsForClassAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((0, 0, 0));
        _classRepositoryMock
            .Setup(x => x.GetEnrollmentsForClassAsync(
                classId,
                null,
                It.Is<IReadOnlyCollection<string>>(statuses =>
                    statuses.Count == 3
                    && statuses.Contains(ClassStudentStatus.Active.ToString())
                    && !statuses.Contains(ClassStudentStatus.Pending.ToString())
                    && statuses.Contains(ClassStudentStatus.Left.ToString())
                    && statuses.Contains(ClassStudentStatus.Removed.ToString())
                    && !statuses.Contains(ClassStudentStatus.Rejected.ToString())),
                null,
                0,
                20,
                null,
                null,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync((
                new List<ClassStudent>
                {
                    CreateClassStudentMembership(classId, memberStudent, "Minh Anh", "student1@test.com", ClassStudentStatus.Active)
                },
                1));
        _classRepositoryMock
            .Setup(x => x.GetAttendanceFactsAsync(
                classId, It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(AttendanceFacts(memberStudent, 0, 0));

        var result = await CreateSut(MockCurrentUser.CreateAuthenticated(userId).Object)
            .GetClassStudentsAsync(new GetClassStudentsInput(classId, null, null, 1, 20));

        result.Items.Should().ContainSingle();
        result.Items[0].EnrollmentStatus.Should().Be(ClassStudentStatus.Active.ToString());
        result.Summary.InactiveCount.Should().Be(0);
    }

    [Theory]
    [InlineData("Rejected")]
    [InlineData("Pending")]
    public async Task GetClassStudents_JoinRequestStatusFilter_ThrowsBadRequest(string status)
    {
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var classId = Guid.NewGuid();
        SetupTeacherUser(userId, teacherId);
        _classRepositoryMock
            .Setup(x => x.GetByIdAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ClassEntity { ClassId = classId, TeacherId = teacherId, ClassName = "Toán 11" });

        var act = () => CreateSut(MockCurrentUser.CreateAuthenticated(userId).Object)
            .GetClassStudentsAsync(new GetClassStudentsInput(classId, null, status, 1, 20));

        await act.Should().ThrowAsync<BadRequestException>();
    }

    [Fact]
    public async Task GetClassStudents_HappyPath_ReturnsPagedItemsAndClassWideSummary()
    {
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var classId = Guid.Parse("a3b53a6f-749a-4dfe-9436-1e7225529ff1");
        var student1 = Guid.Parse("22222222-2222-2222-2222-222222222202");
        var student2 = Guid.Parse("22222222-2222-2222-2222-222222222203");

        SetupTeacherUser(userId, teacherId);
        _classRepositoryMock
            .Setup(x => x.GetByIdAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ClassEntity
            {
                ClassId = classId,
                TeacherId = teacherId,
                ClassName = "Lớp Toán 9A",
                GradeLevel = "9"
            });
        _classRepositoryMock
            .Setup(x => x.GetEnrollmentCountsForClassAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((2, 2, 0));
        _classRepositoryMock
            .Setup(x => x.GetEnrollmentsForClassAsync(
                classId,
                null,
                It.IsAny<IReadOnlyCollection<string>>(),
                null,
                0,
                20,
                null,
                null,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync((
                new List<ClassStudent>
                {
                    CreateClassStudentMembership(classId, student1, "Nguyễn Minh Anh", "student1@test.com", ClassStudentStatus.Active),
                    CreateClassStudentMembership(classId, student2, "Trần Bảo Khang", "student2@test.com", ClassStudentStatus.Active)
                },
                2));
        _classRepositoryMock
            .Setup(x => x.GetAttendanceFactsAsync(
                classId, It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(AttendanceFacts(student1, 19, 20));

        var result = await CreateSut(MockCurrentUser.CreateAuthenticated(userId).Object)
            .GetClassStudentsAsync(new GetClassStudentsInput(classId, null, null, 1, 20));

        result.ClassId.Should().Be(classId);
        result.ClassName.Should().Be("Lớp Toán 9A");
        result.Summary.TotalStudents.Should().Be(2);
        result.Summary.ActiveCount.Should().Be(2);
        result.Summary.InactiveCount.Should().Be(0);
        result.Summary.AvgAttendance.Available.Should().BeFalse();
        result.Items.Should().HaveCount(2);
        result.Items[0].StudentId.Should().Be(student1);
        result.Items[0].FullName.Should().Be("Nguyễn Minh Anh");
        result.Items[0].Metrics.Score.Available.Should().BeFalse();
        result.Items[0].Metrics.AttendanceCounts.Should().Be(new ClassStudentAttendanceCountsDto(19, 20));
        result.Items[1].Metrics.AttendanceCounts.Should().Be(new ClassStudentAttendanceCountsDto(0, 20));
        _classRepositoryMock.Verify(x => x.GetAttendanceFactsAsync(
            classId, It.Is<IReadOnlyCollection<Guid>>(pageItems => pageItems.Count == 2),
            It.IsAny<DateTime>(), It.IsAny<CancellationToken>()), Times.Once);
        result.Page.Should().Be(1);
        result.PageSize.Should().Be(20);
        result.TotalCount.Should().Be(2);
    }

    [Fact]
    public async Task GetClassStudents_SearchAndStatus_ForwardFiltersToRepository()
    {
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var classId = Guid.NewGuid();

        SetupTeacherUser(userId, teacherId);
        _classRepositoryMock
            .Setup(x => x.GetByIdAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ClassEntity { ClassId = classId, TeacherId = teacherId, ClassName = "A" });
        _classRepositoryMock
            .Setup(x => x.GetEnrollmentCountsForClassAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((5, 4, 1));
        _classRepositoryMock
            .Setup(x => x.GetEnrollmentsForClassAsync(
                classId,
                ClassStudentStatus.Active.ToString(),
                It.IsAny<IReadOnlyCollection<string>>(),
                "Minh",
                20,
                20,
                null,
                null,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync((new List<ClassStudent>(), 0));

        var result = await CreateSut(MockCurrentUser.CreateAuthenticated(userId).Object)
            .GetClassStudentsAsync(new GetClassStudentsInput(classId, "Minh", "active", 2, 20));

        result.Page.Should().Be(2);
        result.TotalCount.Should().Be(0);
        result.Summary.TotalStudents.Should().Be(5);
        _classRepositoryMock.Verify(
            x => x.GetEnrollmentsForClassAsync(
                classId,
                ClassStudentStatus.Active.ToString(),
                It.IsAny<IReadOnlyCollection<string>>(),
                "Minh",
                20,
                20,
                null,
                null,
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task GetClassStudents_InvalidStatus_ThrowsBadRequest()
    {
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var classId = Guid.NewGuid();

        SetupTeacherUser(userId, teacherId);
        _classRepositoryMock
            .Setup(x => x.GetByIdAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ClassEntity { ClassId = classId, TeacherId = teacherId, ClassName = "A" });

        var act = () => CreateSut(MockCurrentUser.CreateAuthenticated(userId).Object)
            .GetClassStudentsAsync(new GetClassStudentsInput(classId, null, "Paused", 1, 20));

        await act.Should().ThrowAsync<BadRequestException>();
    }

    private (Guid ClassId, Guid UserId, Dictionary<string, Guid> Students, Mock<TuteClass.Application.Services.Analytics.IStudentAssessmentService> Assessment)
        SetupScoredClass()
    {
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var classId = Guid.NewGuid();
        // Repository order is by name; scores and levels are computed by the assessment service.
        var scores = new (string Name, decimal? Score, string? Level)[]
        {
            ("An", 7.5m, "Fair"),
            ("Bình", null, null),
            ("Chi", 8.3m, "Good"),
            ("Dũng", 5.3m, "Average"),
            ("Giang", 7.5m, "Fair"),
        };
        var students = scores.ToDictionary(s => s.Name, _ => Guid.NewGuid());

        SetupTeacherUser(userId, teacherId);
        _classRepositoryMock
            .Setup(x => x.GetByIdAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ClassEntity { ClassId = classId, TeacherId = teacherId, ClassName = "A" });
        _classRepositoryMock
            .Setup(x => x.GetEnrollmentCountsForClassAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((5, 5, 0));
        _classRepositoryMock
            .Setup(x => x.GetEnrollmentsForClassAsync(
                classId, null, It.IsAny<IReadOnlyCollection<string>>(), null, 0, int.MaxValue, null, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync((
                scores.Select(s => CreateClassStudentMembership(
                    classId, students[s.Name], s.Name, $"{s.Name}@test.com", ClassStudentStatus.Active)).ToList(),
                scores.Length));
        _classRepositoryMock
            .Setup(x => x.GetAttendanceFactsAsync(
                classId, It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ClassAttendanceFactsDto([], []));

        var assessment = new Mock<TuteClass.Application.Services.Analytics.IStudentAssessmentService>();
        assessment
            .Setup(x => x.GetListFieldsForStudentsAsync(
                classId,
                It.IsAny<IReadOnlyCollection<Guid>>(),
                It.IsAny<IReadOnlyDictionary<Guid, (int Present, int Completed)>?>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(scores.ToDictionary(
                s => students[s.Name],
                s => new TuteClass.Application.Services.Analytics.StudentListAssessmentFields(s.Score, s.Level, [], false)));

        return (classId, userId, students, assessment);
    }

    [Fact]
    public async Task GetClassStudents_SortByAverageScore_PagesAfterSortingAndPutsUnscoredLast()
    {
        var (classId, userId, _, assessment) = SetupScoredClass();
        var sut = CreateSut(MockCurrentUser.CreateAuthenticated(userId).Object, studentAssessmentService: assessment.Object);

        var first = await sut.GetClassStudentsAsync(
            new GetClassStudentsInput(classId, null, null, 1, 3, SortBy: "averageScore", SortDirection: "desc"));
        var second = await sut.GetClassStudentsAsync(
            new GetClassStudentsInput(classId, null, null, 2, 3, SortBy: "averageScore", SortDirection: "desc"));
        var ascending = await sut.GetClassStudentsAsync(
            new GetClassStudentsInput(classId, null, null, 1, 5, SortBy: "AverageScore", SortDirection: "ASC"));

        first.TotalCount.Should().Be(5);
        first.Items.Select(i => i.FullName).Should().Equal("Chi", "An", "Giang");
        second.Items.Select(i => i.FullName).Should().Equal("Dũng", "Bình");
        ascending.Items.Select(i => i.FullName).Should().Equal("Dũng", "An", "Giang", "Chi", "Bình");
    }

    [Theory]
    [InlineData("fair", new[] { "An", "Giang" })]
    [InlineData("Good", new[] { "Chi" })]
    [InlineData("None", new[] { "Bình" })]
    [InlineData("Weak", new string[0])]
    public async Task GetClassStudents_AcademicLevelFilter_CountsOnlyMatchingStudents(string level, string[] expected)
    {
        var (classId, userId, _, assessment) = SetupScoredClass();

        var result = await CreateSut(MockCurrentUser.CreateAuthenticated(userId).Object, studentAssessmentService: assessment.Object)
            .GetClassStudentsAsync(new GetClassStudentsInput(classId, null, null, 1, 20, AcademicLevel: level));

        result.TotalCount.Should().Be(expected.Length);
        result.Items.Select(i => i.FullName).Should().Equal(expected);
        result.Summary.TotalStudents.Should().Be(5);
    }

    [Fact]
    public async Task GetClassStudents_SortByNameDescending_PagesInTheRepository()
    {
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var classId = Guid.NewGuid();
        SetupTeacherUser(userId, teacherId);
        _classRepositoryMock
            .Setup(x => x.GetByIdAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ClassEntity { ClassId = classId, TeacherId = teacherId, ClassName = "A" });
        _classRepositoryMock
            .Setup(x => x.GetEnrollmentCountsForClassAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((0, 0, 0));
        _classRepositoryMock
            .Setup(x => x.GetEnrollmentsForClassAsync(
                classId, null, It.IsAny<IReadOnlyCollection<string>>(), null, 20, 20, "name", "desc", It.IsAny<CancellationToken>()))
            .ReturnsAsync((new List<ClassStudent>(), 0));

        await CreateSut(MockCurrentUser.CreateAuthenticated(userId).Object)
            .GetClassStudentsAsync(new GetClassStudentsInput(classId, null, null, 2, 20, SortBy: "name", SortDirection: "desc"));

        _classRepositoryMock.Verify(x => x.GetEnrollmentsForClassAsync(
            classId, null, It.IsAny<IReadOnlyCollection<string>>(), null, 20, 20, "name", "desc", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData("Brilliant", null, null, "ClassStudent.InvalidAcademicLevel")]
    [InlineData(null, "attendance", null, "ClassStudent.InvalidSort")]
    [InlineData(null, "name", "down", "ClassStudent.InvalidSortDirection")]
    public async Task GetClassStudents_InvalidLevelOrSort_ThrowsBadRequest(
        string? level, string? sortBy, string? direction, string code)
    {
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var classId = Guid.NewGuid();
        SetupTeacherUser(userId, teacherId);
        _classRepositoryMock
            .Setup(x => x.GetByIdAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ClassEntity { ClassId = classId, TeacherId = teacherId, ClassName = "A" });

        var act = () => CreateSut(MockCurrentUser.CreateAuthenticated(userId).Object)
            .GetClassStudentsAsync(new GetClassStudentsInput(classId, null, null, 1, 20, level, sortBy, direction));

        (await act.Should().ThrowAsync<BadRequestException>()).Which.Code.Should().Be(code);
    }

    [Fact]
    public async Task GetClassStudents_OtherTeacher_ThrowsForbidden()
    {
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var classId = Guid.NewGuid();

        SetupTeacherUser(userId, teacherId);
        _classRepositoryMock
            .Setup(x => x.GetByIdAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ClassEntity
            {
                ClassId = classId,
                TeacherId = Guid.NewGuid(),
                ClassName = "Other"
            });

        var act = () => CreateSut(MockCurrentUser.CreateAuthenticated(userId).Object)
            .GetClassStudentsAsync(new GetClassStudentsInput(classId, null, null, 1, 20));

        await act.Should().ThrowAsync<ForbiddenException>()
            .WithMessage("You can only view students for your own classes.");
    }

    [Fact]
    public async Task GetClassStudents_UnknownClass_ThrowsNotFound()
    {
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var classId = Guid.NewGuid();

        SetupTeacherUser(userId, teacherId);
        _classRepositoryMock
            .Setup(x => x.GetByIdAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((ClassEntity?)null);

        var act = () => CreateSut(MockCurrentUser.CreateAuthenticated(userId).Object)
            .GetClassStudentsAsync(new GetClassStudentsInput(classId, null, null, 1, 20));

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task GetClassStudents_StudentCaller_ThrowsForbidden()
    {
        var userId = Guid.NewGuid();
        _userRepositoryMock
            .Setup(x => x.GetByIdWithProfilesAsync(userId, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new User
            {
                UserId = userId,
                FullName = "Student",
                Email = "s@test.com",
                StudentProfile = new StudentProfile { StudentId = Guid.NewGuid(), UserId = userId },
                TeacherProfile = null
            });

        var act = () => CreateSut(MockCurrentUser.CreateAuthenticated(userId).Object)
            .GetClassStudentsAsync(new GetClassStudentsInput(Guid.NewGuid(), null, null, 1, 20));

        await act.Should().ThrowAsync<ForbiddenException>()
            .WithMessage("Only teachers can view class students.");
    }

    [Fact]
    public async Task GetClassStudentDetail_HappyPath_ReturnsProfileAndStubs()
    {
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var classId = Guid.Parse("a3b53a6f-749a-4dfe-9436-1e7225529ff1");
        var studentId = Guid.Parse("22222222-2222-2222-2222-222222222202");

        SetupTeacherUser(userId, teacherId);
        _classRepositoryMock
            .Setup(x => x.GetByIdAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ClassEntity
            {
                ClassId = classId,
                TeacherId = teacherId,
                ClassName = "Lớp Toán 9A",
                GradeLevel = "9"
            });
        _classRepositoryMock
            .Setup(x => x.GetEnrollmentAsync(classId, studentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(CreateClassStudentMembership(
                classId,
                studentId,
                "Nguyễn Minh Anh",
                "student1@test.com",
                ClassStudentStatus.Active,
                schoolName: "THCS Demo"));

        var result = await CreateSut(MockCurrentUser.CreateAuthenticated(userId).Object)
            .GetClassStudentDetailAsync(new GetClassStudentDetailInput(classId, studentId));

        result.ClassId.Should().Be(classId);
        result.ClassName.Should().Be("Lớp Toán 9A");
        result.GradeLevel.Should().Be("9");
        result.StudentId.Should().Be(studentId);
        result.FullName.Should().Be("Nguyễn Minh Anh");
        result.Profile.SchoolName.Should().Be("THCS Demo");
        result.Summary.Score.Available.Should().BeFalse();
        result.Tabs.Tuition.Available.Should().BeFalse();
        result.Tabs.Overview.Available.Should().BeFalse();
    }

    [Fact]
    public async Task GetClassStudentDetail_NotEnrolled_ThrowsNotFound()
    {
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var classId = Guid.NewGuid();
        var studentId = Guid.NewGuid();

        SetupTeacherUser(userId, teacherId);
        _classRepositoryMock
            .Setup(x => x.GetByIdAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ClassEntity { ClassId = classId, TeacherId = teacherId, ClassName = "A" });
        _classRepositoryMock
            .Setup(x => x.GetEnrollmentAsync(classId, studentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((ClassStudent?)null);

        var act = () => CreateSut(MockCurrentUser.CreateAuthenticated(userId).Object)
            .GetClassStudentDetailAsync(new GetClassStudentDetailInput(classId, studentId));

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task GetJoinRequests_HappyPath_ReturnsPendingRequests()
    {
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var classId = Guid.NewGuid();
        var studentId = Guid.NewGuid();

        SetupTeacherUser(userId, teacherId);
        _classRepositoryMock
            .Setup(x => x.GetByIdAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ClassEntity
            {
                ClassId = classId,
                TeacherId = teacherId,
                ClassName = "Lớp Toán 9A"
            });
        _classRepositoryMock
            .Setup(x => x.GetEnrollmentsForClassAsync(
                classId,
                null,
                It.Is<IReadOnlyCollection<string>>(statuses =>
                    statuses.Contains(ClassStudentStatus.Pending.ToString()) &&
                    statuses.Contains(ClassStudentStatus.Active.ToString()) &&
                    statuses.Contains(ClassStudentStatus.Rejected.ToString()) &&
                    statuses.Count == 3),
                "Minh",
                0,
                20,
                "requestedAt",
                "desc",
                It.IsAny<CancellationToken>()))
            .ReturnsAsync((
                new List<ClassStudent>
                {
                    CreateClassStudentMembership(
                        classId,
                        studentId,
                        "Nguyễn Minh Anh",
                        "student@test.com",
                        ClassStudentStatus.Pending)
                },
                1));

        var result = await CreateSut(MockCurrentUser.CreateAuthenticated(userId).Object)
            .GetJoinRequestsAsync(new ClassJoinRequestsInput(classId, "Minh", null, "requestedAt", "desc", 1, 20));

        result.ClassId.Should().Be(classId);
        result.ClassName.Should().Be("Lớp Toán 9A");
        result.TotalCount.Should().Be(1);
        result.Items.Should().ContainSingle();
        result.Items[0].StudentId.Should().Be(studentId);
        result.Items[0].FullName.Should().Be("Nguyễn Minh Anh");
    }

    [Fact]
    public async Task ApproveJoinRequest_PendingEnrollment_ActivatesEnrollment()
    {
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var classId = Guid.NewGuid();
        var studentId = Guid.NewGuid();
        var now = new DateTime(2026, 8, 13, 8, 0, 0, DateTimeKind.Utc);
        var enrollment = CreateClassStudentMembership(
            classId,
            studentId,
            "Nguyễn Minh Anh",
            "student@test.com",
            ClassStudentStatus.Pending);

        SetupTeacherUser(userId, teacherId);
        _dateTimeMock.Setup(x => x.UtcNow).Returns(now);
        _classRepositoryMock
            .Setup(x => x.GetByIdAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ClassEntity { ClassId = classId, TeacherId = teacherId, ClassName = "A" });
        _classRepositoryMock
            .Setup(x => x.GetEnrollmentForUpdateAsync(classId, studentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(enrollment);

        var result = await CreateSut(MockCurrentUser.CreateAuthenticated(userId).Object)
            .ApproveJoinRequestAsync(new ManageJoinRequestInput(classId, studentId));

        result.EnrollmentStatus.Should().Be(ClassStudentStatus.Active.ToString());
        result.UpdatedAt.Should().Be(now);
        enrollment.Status.Should().Be(ClassStudentStatus.Active.ToString());
        enrollment.UpdatedAt.Should().BeNull();
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task RejectJoinRequest_PendingEnrollment_RejectsEnrollment()
    {
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var classId = Guid.NewGuid();
        var studentId = Guid.NewGuid();
        var now = new DateTime(2026, 8, 13, 8, 0, 0, DateTimeKind.Utc);
        var enrollment = CreateClassStudentMembership(
            classId,
            studentId,
            "Nguyễn Minh Anh",
            "student@test.com",
            ClassStudentStatus.Pending);

        SetupTeacherUser(userId, teacherId);
        _dateTimeMock.Setup(x => x.UtcNow).Returns(now);
        _classRepositoryMock
            .Setup(x => x.GetByIdAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ClassEntity { ClassId = classId, TeacherId = teacherId, ClassName = "A" });
        _classRepositoryMock
            .Setup(x => x.GetEnrollmentForUpdateAsync(classId, studentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(enrollment);

        var result = await CreateSut(MockCurrentUser.CreateAuthenticated(userId).Object)
            .RejectJoinRequestAsync(new ManageJoinRequestInput(classId, studentId));

        result.EnrollmentStatus.Should().Be(ClassStudentStatus.Rejected.ToString());
        result.UpdatedAt.Should().Be(now);
        enrollment.Status.Should().Be(ClassStudentStatus.Rejected.ToString());
        enrollment.UpdatedAt.Should().BeNull();
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ApproveJoinRequest_ActiveEnrollment_ThrowsConflict()
    {
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var classId = Guid.NewGuid();
        var studentId = Guid.NewGuid();

        SetupTeacherUser(userId, teacherId);
        _classRepositoryMock
            .Setup(x => x.GetByIdAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ClassEntity { ClassId = classId, TeacherId = teacherId, ClassName = "A" });
        _classRepositoryMock
            .Setup(x => x.GetEnrollmentForUpdateAsync(classId, studentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(CreateClassStudentMembership(
                classId,
                studentId,
                "Nguyễn Minh Anh",
                "student@test.com",
                ClassStudentStatus.Active));

        var act = () => CreateSut(MockCurrentUser.CreateAuthenticated(userId).Object)
            .ApproveJoinRequestAsync(new ManageJoinRequestInput(classId, studentId));

        await act.Should().ThrowAsync<ConflictException>()
            .Where(exception => exception.Code == "ClassJoinRequest.NotPending");
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ChangeStudentClass_HappyPath_RemovesSourceAndCreatesTargetActive()
    {
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var sourceClassId = Guid.NewGuid();
        var targetClassId = Guid.NewGuid();
        var studentId = Guid.NewGuid();
        var subjectId = Guid.NewGuid();
        var now = new DateTime(2026, 8, 13, 10, 0, 0, DateTimeKind.Utc);
        var sourceEnrollment = CreateClassStudentMembership(
            sourceClassId,
            studentId,
            "Bảo Khang",
            "student2@test.com",
            ClassStudentStatus.Active);

        SetupTeacherUser(userId, teacherId);
        _dateTimeMock.Setup(x => x.UtcNow).Returns(now);
        _classRepositoryMock
            .Setup(x => x.GetByIdAsync(sourceClassId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ClassEntity
            {
                ClassId = sourceClassId,
                TeacherId = teacherId,
                SubjectId = subjectId,
                ClassName = "Toán 9A",
                Status = ClassStatus.Active.ToString()
            });
        _classRepositoryMock
            .Setup(x => x.GetByIdAsync(targetClassId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ClassEntity
            {
                ClassId = targetClassId,
                TeacherId = teacherId,
                SubjectId = subjectId,
                ClassName = "Toán 9B",
                Status = ClassStatus.Active.ToString()
            });
        _classRepositoryMock
            .Setup(x => x.GetEnrollmentForUpdateAsync(sourceClassId, studentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(sourceEnrollment);
        _classRepositoryMock
            .Setup(x => x.GetEnrollmentForUpdateAsync(targetClassId, studentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((ClassStudent?)null);

        var result = await CreateSut(MockCurrentUser.CreateAuthenticated(userId).Object)
            .ChangeStudentClassAsync(sourceClassId, studentId, new ChangeStudentClassInput(targetClassId));

        result.SourceStatus.Should().Be(ClassStudentStatus.Removed.ToString());
        result.TargetStatus.Should().Be(ClassStudentStatus.Active.ToString());
        result.SourceClassName.Should().Be("Toán 9A");
        result.TargetClassName.Should().Be("Toán 9B");
        result.JoinedAt.Should().Be(now);
        sourceEnrollment.Status.Should().Be(ClassStudentStatus.Removed.ToString());
        _classRepositoryMock.Verify(
            x => x.AddEnrollmentAsync(
                It.Is<ClassStudent>(e =>
                    e.ClassId == targetClassId &&
                    e.StudentId == studentId &&
                    e.Status == ClassStudentStatus.Active.ToString()),
                It.IsAny<CancellationToken>()),
            Times.Once);
        _classRepositoryMock.Verify(
            x => x.LockClassesForUpdateAsync(
                It.Is<IReadOnlyCollection<Guid>>(ids =>
                    ids.Contains(sourceClassId) && ids.Contains(targetClassId)),
                It.IsAny<CancellationToken>()),
            Times.Once);
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ChangeStudentClass_SameClass_ThrowsBadRequest()
    {
        var classId = Guid.NewGuid();
        var act = () => CreateSut(MockCurrentUser.CreateAuthenticated(Guid.NewGuid()).Object)
            .ChangeStudentClassAsync(classId, Guid.NewGuid(), new ChangeStudentClassInput(classId));

        var exception = await act.Should().ThrowAsync<BadRequestException>();
        exception.Which.Code.Should().Be("ClassStudent.SameClass");
    }

    [Fact]
    public async Task ChangeStudentClass_DifferentSubject_ThrowsConflict()
    {
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var sourceClassId = Guid.NewGuid();
        var targetClassId = Guid.NewGuid();
        var studentId = Guid.NewGuid();

        SetupTeacherUser(userId, teacherId);
        _classRepositoryMock
            .Setup(x => x.GetByIdAsync(sourceClassId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ClassEntity
            {
                ClassId = sourceClassId,
                TeacherId = teacherId,
                SubjectId = Guid.NewGuid(),
                ClassName = "Toán 9A",
                Status = ClassStatus.Active.ToString()
            });
        _classRepositoryMock
            .Setup(x => x.GetByIdAsync(targetClassId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ClassEntity
            {
                ClassId = targetClassId,
                TeacherId = teacherId,
                SubjectId = Guid.NewGuid(),
                ClassName = "Anh giao tiếp ĐH",
                Status = ClassStatus.Active.ToString()
            });

        var act = () => CreateSut(MockCurrentUser.CreateAuthenticated(userId).Object)
            .ChangeStudentClassAsync(sourceClassId, studentId, new ChangeStudentClassInput(targetClassId));

        await act.Should().ThrowAsync<ConflictException>()
            .Where(e => e.Code == "ClassStudent.DifferentSubject");
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ChangeStudentClass_DifferentGradeLevel_ThrowsConflict()
    {
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var sourceClassId = Guid.NewGuid();
        var targetClassId = Guid.NewGuid();
        var studentId = Guid.NewGuid();
        var subjectId = Guid.NewGuid();

        SetupTeacherUser(userId, teacherId);
        _classRepositoryMock
            .Setup(x => x.GetByIdAsync(sourceClassId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ClassEntity
            {
                ClassId = sourceClassId,
                TeacherId = teacherId,
                SubjectId = subjectId,
                GradeLevel = "9",
                ClassName = "Toán 9A",
                Status = ClassStatus.Active.ToString()
            });
        _classRepositoryMock
            .Setup(x => x.GetByIdAsync(targetClassId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ClassEntity
            {
                ClassId = targetClassId,
                TeacherId = teacherId,
                SubjectId = subjectId,
                GradeLevel = "8",
                ClassName = "Toán 8A",
                Status = ClassStatus.Active.ToString()
            });

        var act = () => CreateSut(MockCurrentUser.CreateAuthenticated(userId).Object)
            .ChangeStudentClassAsync(sourceClassId, studentId, new ChangeStudentClassInput(targetClassId));

        await act.Should().ThrowAsync<ConflictException>()
            .Where(e => e.Code == "ClassStudent.DifferentGradeLevel");
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ChangeStudentClass_TargetOwnedByOtherTeacher_ThrowsForbidden()
    {
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var sourceClassId = Guid.NewGuid();
        var targetClassId = Guid.NewGuid();
        var studentId = Guid.NewGuid();

        SetupTeacherUser(userId, teacherId);
        _classRepositoryMock
            .Setup(x => x.GetByIdAsync(sourceClassId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ClassEntity
            {
                ClassId = sourceClassId,
                TeacherId = teacherId,
                ClassName = "Toán 9A",
                Status = ClassStatus.Active.ToString()
            });
        _classRepositoryMock
            .Setup(x => x.GetByIdAsync(targetClassId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ClassEntity
            {
                ClassId = targetClassId,
                TeacherId = Guid.NewGuid(),
                ClassName = "Toán khác GV",
                Status = ClassStatus.Active.ToString()
            });

        var act = () => CreateSut(MockCurrentUser.CreateAuthenticated(userId).Object)
            .ChangeStudentClassAsync(sourceClassId, studentId, new ChangeStudentClassInput(targetClassId));

        await act.Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task ChangeStudentClass_SourceNotActive_ThrowsConflict()
    {
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var sourceClassId = Guid.NewGuid();
        var targetClassId = Guid.NewGuid();
        var studentId = Guid.NewGuid();

        SetupTeacherUser(userId, teacherId);
        _classRepositoryMock
            .Setup(x => x.GetByIdAsync(sourceClassId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ClassEntity
            {
                ClassId = sourceClassId,
                TeacherId = teacherId,
                ClassName = "Toán 9A",
                Status = ClassStatus.Active.ToString()
            });
        _classRepositoryMock
            .Setup(x => x.GetByIdAsync(targetClassId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ClassEntity
            {
                ClassId = targetClassId,
                TeacherId = teacherId,
                ClassName = "Toán 9B",
                Status = ClassStatus.Active.ToString()
            });
        _classRepositoryMock
            .Setup(x => x.GetEnrollmentForUpdateAsync(sourceClassId, studentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(CreateClassStudentMembership(
                sourceClassId,
                studentId,
                "Bảo Khang",
                "student2@test.com",
                ClassStudentStatus.Left));

        var act = () => CreateSut(MockCurrentUser.CreateAuthenticated(userId).Object)
            .ChangeStudentClassAsync(sourceClassId, studentId, new ChangeStudentClassInput(targetClassId));

        await act.Should().ThrowAsync<ConflictException>()
            .Where(e => e.Code == "ClassStudent.NotActive");
    }

    [Fact]
    public async Task ChangeStudentClass_TargetAlreadyActive_ThrowsConflict()
    {
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var sourceClassId = Guid.NewGuid();
        var targetClassId = Guid.NewGuid();
        var studentId = Guid.NewGuid();

        SetupTeacherUser(userId, teacherId);
        _classRepositoryMock
            .Setup(x => x.GetByIdAsync(sourceClassId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ClassEntity
            {
                ClassId = sourceClassId,
                TeacherId = teacherId,
                ClassName = "Toán 9A",
                Status = ClassStatus.Active.ToString()
            });
        _classRepositoryMock
            .Setup(x => x.GetByIdAsync(targetClassId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ClassEntity
            {
                ClassId = targetClassId,
                TeacherId = teacherId,
                ClassName = "Toán 9B",
                Status = ClassStatus.Active.ToString()
            });
        _classRepositoryMock
            .Setup(x => x.GetEnrollmentForUpdateAsync(sourceClassId, studentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(CreateClassStudentMembership(
                sourceClassId,
                studentId,
                "Minh Anh",
                "student1@test.com",
                ClassStudentStatus.Active));
        _classRepositoryMock
            .Setup(x => x.GetEnrollmentForUpdateAsync(targetClassId, studentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(CreateClassStudentMembership(
                targetClassId,
                studentId,
                "Minh Anh",
                "student1@test.com",
                ClassStudentStatus.Active));

        var act = () => CreateSut(MockCurrentUser.CreateAuthenticated(userId).Object)
            .ChangeStudentClassAsync(sourceClassId, studentId, new ChangeStudentClassInput(targetClassId));

        await act.Should().ThrowAsync<ConflictException>()
            .Where(e => e.Code == "ClassStudent.AlreadyJoined");
    }

    [Fact]
    public async Task ChangeStudentClass_TargetPreviouslyRemoved_ReactivatesEnrollment()
    {
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var sourceClassId = Guid.NewGuid();
        var targetClassId = Guid.NewGuid();
        var studentId = Guid.NewGuid();
        var subjectId = Guid.NewGuid();
        var now = new DateTime(2026, 8, 13, 11, 0, 0, DateTimeKind.Utc);
        var sourceEnrollment = CreateClassStudentMembership(
            sourceClassId,
            studentId,
            "Bảo Khang",
            "student2@test.com",
            ClassStudentStatus.Active);
        var targetEnrollment = CreateClassStudentMembership(
            targetClassId,
            studentId,
            "Bảo Khang",
            "student2@test.com",
            ClassStudentStatus.Removed);
        var firstJoinedAt = targetEnrollment.JoinedAt;

        SetupTeacherUser(userId, teacherId);
        _dateTimeMock.Setup(x => x.UtcNow).Returns(now);
        _classRepositoryMock
            .Setup(x => x.GetByIdAsync(sourceClassId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ClassEntity
            {
                ClassId = sourceClassId,
                TeacherId = teacherId,
                SubjectId = subjectId,
                ClassName = "Toán 9A",
                Status = ClassStatus.Active.ToString()
            });
        _classRepositoryMock
            .Setup(x => x.GetByIdAsync(targetClassId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ClassEntity
            {
                ClassId = targetClassId,
                TeacherId = teacherId,
                SubjectId = subjectId,
                ClassName = "Toán 9B",
                Status = ClassStatus.Active.ToString()
            });
        _classRepositoryMock
            .Setup(x => x.GetEnrollmentForUpdateAsync(sourceClassId, studentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(sourceEnrollment);
        _classRepositoryMock
            .Setup(x => x.GetEnrollmentForUpdateAsync(targetClassId, studentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(targetEnrollment);

        var result = await CreateSut(MockCurrentUser.CreateAuthenticated(userId).Object)
            .ChangeStudentClassAsync(sourceClassId, studentId, new ChangeStudentClassInput(targetClassId));

        result.TargetStatus.Should().Be(ClassStudentStatus.Active.ToString());
        targetEnrollment.Status.Should().Be(ClassStudentStatus.Active.ToString());
        targetEnrollment.JoinedAt.Should().Be(firstJoinedAt);
        targetEnrollment.TuitionStartDate.Should().Be(DateOnly.FromDateTime(now.AddHours(7)));
        result.JoinedAt.Should().Be(firstJoinedAt);
        sourceEnrollment.Status.Should().Be(ClassStudentStatus.Removed.ToString());
        _classRepositoryMock.Verify(
            x => x.AddEnrollmentAsync(It.IsAny<ClassStudent>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Theory]
    [InlineData("Active", "Completed", true)]
    [InlineData("Completed", "Completed", false)]
    [InlineData("Completed", "Active", false)]
    [InlineData("Active", "Active", false)]
    public async Task UpdateClassSettings_NotifiesActiveStudentsOnlyWhenClassBecomesCompleted(
        string currentStatus,
        string requestedStatus,
        bool shouldNotify)
    {
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var subjectId = Guid.NewGuid();
        var classId = Guid.NewGuid();
        var studentUserIds = new List<Guid> { Guid.NewGuid(), Guid.NewGuid() };
        var now = new DateTime(2026, 12, 13, 5, 0, 0, DateTimeKind.Utc);
        SetupTeacherUser(userId, teacherId);
        _dateTimeMock.Setup(x => x.UtcNow).Returns(now);
        _classRepositoryMock
            .Setup(x => x.GetByIdWithDetailsAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ClassEntity
            {
                ClassId = classId,
                TeacherId = teacherId,
                SubjectId = subjectId,
                ClassName = "Toán 9A",
                NormalizedClassName = ClassNameNormalizer.Normalize("Toán 9A"),
                GradeLevel = ClassGradeLevels.Grade9,
                FeeType = ClassFeeType.Monthly.ToString(),
                FeeAmount = 500000m,
                Status = currentStatus,
                Subject = new Subject { SubjectId = subjectId, SubjectName = "Toán" },
                ClassSettings = new ClassSettings { ClassId = classId }
            });
        _classRepositoryMock
            .Setup(x => x.GetActiveStudentUserIdsForClassAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(studentUserIds);
        var outboxWriter = new Mock<INotificationOutboxWriter>();
        var sut = CreateSut(
            MockCurrentUser.CreateAuthenticated(userId).Object,
            notificationOutboxWriter: outboxWriter.Object);

        await sut.UpdateClassSettingsAsync(
            classId,
            new UpdateClassSettingsInput(
                "Toán 9A",
                null,
                "Grade9",
                null,
                ClassFeeType.Monthly.ToString(),
                500000m,
                requestedStatus,
                new ClassSettingsInput()));

        if (shouldNotify)
        {
            outboxWriter.Verify(
                x => x.EnqueueAsync(
                    It.Is<NotificationOutboxEnqueueCommand>(command =>
                        command.EventType == NotificationEventTypes.ClassCompleted
                        && command.Title == "Lớp đã kết thúc"
                        && command.Summary == "Lớp Toán 9A đã được giáo viên đánh dấu hoàn thành."
                        && command.RelatedEntityType == "Class"
                        && command.ClassId == classId
                        && command.RecipientUserIds.SequenceEqual(studentUserIds)
                        && !command.RecipientUserIds.Contains(userId)),
                    It.IsAny<CancellationToken>()),
                Times.Once);
        }
        else
        {
            outboxWriter.Verify(
                x => x.EnqueueAsync(It.IsAny<NotificationOutboxEnqueueCommand>(), It.IsAny<CancellationToken>()),
                Times.Never);
        }
    }

    private void SetupTeacherUser(Guid userId, Guid teacherId)
    {
        _userRepositoryMock
            .Setup(x => x.GetByIdWithProfilesAsync(userId, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new User
            {
                UserId = userId,
                FullName = "Teacher",
                Email = "teacher@test.com",
                TeacherProfile = new TeacherProfile { TeacherId = teacherId, UserId = userId }
            });
    }

    private static ClassStudent CreateClassStudentMembership(
        Guid classId,
        Guid studentId,
        string fullName,
        string email,
        ClassStudentStatus status,
        string? schoolName = null)
    {
        var user = new User
        {
            UserId = Guid.NewGuid(),
            FullName = fullName,
            Email = email
        };

        return new ClassStudent
        {
            ClassStudentId = Guid.NewGuid(),
            ClassId = classId,
            StudentId = studentId,
            JoinedAt = new DateTime(2026, 8, 1, 0, 0, 0, DateTimeKind.Utc),
            Status = status.ToString(),
            Student = new StudentProfile
            {
                StudentId = studentId,
                UserId = user.UserId,
                SchoolName = schoolName,
                User = user
            }
        };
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

    [Fact]
    public async Task GenerateInvitation_TeacherOwnsClass_CreatesInvitation()
    {
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var classId = Guid.NewGuid();
        var expiresAt = new DateTime(2026, 8, 12, 0, 0, 0, DateTimeKind.Utc);

        var classes = new Mock<IClassRepository>();
        classes.Setup(x => x.GetByIdAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ClassEntity { ClassId = classId, TeacherId = teacherId });
        classes.Setup(x => x.InviteCodeExistsAsync("12345678", It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);
        classes.Setup(x => x.InviteTokenExistsAsync("token", It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        var users = new Mock<IUserRepository>();
        users.Setup(x => x.GetByIdWithProfilesAsync(userId, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new User
            {
                UserId = userId,
                TeacherProfile = new TeacherProfile { TeacherId = teacherId, UserId = userId }
            });

        var tokens = new Mock<ISecureTokenGenerator>();
        tokens.Setup(x => x.GenerateNumericCode(8)).Returns("12345678");
        tokens.Setup(x => x.GenerateToken(48)).Returns("token");

        var links = new Mock<IAuthLinkBuilder>();
        links.Setup(x => x.BuildClassInvitationLink("token")).Returns("http://localhost:8081/join-class?token=token");

        var uow = new Mock<IUnitOfWork>();
        var sut = CreateSut(
            classes.Object,
            users.Object,
            uow.Object,
            MockCurrentUser.CreateAuthenticated(userId).Object,
            tokens.Object,
            links.Object);

        var result = await sut.GenerateInvitationAsync(
            classId,
            new GenerateClassInvitationInput(10, expiresAt));

        result.ClassId.Should().Be(classId);
        result.InviteCode.Should().Be("12345678");
        result.InviteToken.Should().Be("token");
        result.InviteLink.Should().Be("http://localhost:8081/join-class?token=token");
        result.MaxUses.Should().Be(10);
        result.UsedCount.Should().Be(0);
        result.ExpiresAt.Should().Be(expiresAt);
        result.IsActive.Should().BeTrue();
        result.CreatedByUserId.Should().Be(userId);

        classes.Verify(x => x.AddInvitationAsync(
            It.Is<ClassInvitation>(i =>
                i.ClassId == classId &&
                i.InviteCode == "12345678" &&
                i.InviteToken == "token" &&
                i.MaxUses == 10 &&
                i.CreatedByUserId == userId),
            It.IsAny<CancellationToken>()),
            Times.Once);
        uow.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task GenerateInvitation_NonTeacher_ThrowsBadRequest()
    {
        var userId = Guid.NewGuid();
        var users = new Mock<IUserRepository>();
        users.Setup(x => x.GetByIdWithProfilesAsync(userId, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new User { UserId = userId });

        var sut = CreateSut(userRepository: users.Object, currentUser: MockCurrentUser.CreateAuthenticated(userId).Object);

        var act = () => sut.GenerateInvitationAsync(
            Guid.NewGuid(),
            new GenerateClassInvitationInput(null, null));

        await act.Should().ThrowAsync<BadRequestException>()
            .WithMessage("Only teachers can generate class invitations.");
    }

    [Fact]
    public async Task GenerateInvitation_ClassBelongsToAnotherTeacher_ThrowsForbidden()
    {
        var userId = Guid.NewGuid();
        var classId = Guid.NewGuid();
        var users = new Mock<IUserRepository>();
        users.Setup(x => x.GetByIdWithProfilesAsync(userId, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new User
            {
                UserId = userId,
                TeacherProfile = new TeacherProfile { TeacherId = Guid.NewGuid(), UserId = userId }
            });

        var classes = new Mock<IClassRepository>();
        classes.Setup(x => x.GetByIdAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ClassEntity { ClassId = classId, TeacherId = Guid.NewGuid() });

        var sut = CreateSut(classes.Object, users.Object, currentUser: MockCurrentUser.CreateAuthenticated(userId).Object);

        var act = () => sut.GenerateInvitationAsync(
            classId,
            new GenerateClassInvitationInput(null, null));

        await act.Should().ThrowAsync<ForbiddenException>()
            .WithMessage("You can only generate invitations for your own classes.");
    }

    [Fact]
    public async Task GenerateInvitation_InvalidMaxUses_ThrowsValidationException()
    {
        var sut = CreateSut();

        var act = () => sut.GenerateInvitationAsync(
            Guid.NewGuid(),
            new GenerateClassInvitationInput(0, null));

        await act.Should().ThrowAsync<TuteClass.Application.Common.Exceptions.ValidationException>();
    }

    [Fact]
    public async Task GetInvitations_TeacherOwnsClass_ReturnsInvitations()
    {
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var classId = Guid.NewGuid();
        var invitationId = Guid.NewGuid();

        SetupTeacherUser(userId, teacherId);
        _classRepositoryMock
            .Setup(x => x.GetByIdAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ClassEntity
            {
                ClassId = classId,
                TeacherId = teacherId,
                ClassName = "Lớp Toán 9A"
            });
        _classRepositoryMock
            .Setup(x => x.GetInvitationsForClassAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                new ClassInvitation
                {
                    InvitationId = invitationId,
                    ClassId = classId,
                    InviteCode = "12345678",
                    InviteToken = "token",
                    MaxUses = 10,
                    UsedCount = 2,
                    ExpiresAt = new DateTime(2026, 8, 12, 0, 0, 0, DateTimeKind.Utc),
                    IsActive = true,
                    CreatedByUserId = userId,
                    CreatedAt = new DateTime(2026, 8, 11, 0, 0, 0, DateTimeKind.Utc)
                }
            ]);
        _authLinkBuilderMock
            .Setup(x => x.BuildClassInvitationLink("token"))
            .Returns("http://localhost:8081/join-class?token=token");

        var result = await CreateSut(MockCurrentUser.CreateAuthenticated(userId).Object)
            .GetInvitationsAsync(classId);

        result.ClassId.Should().Be(classId);
        result.ClassName.Should().Be("Lớp Toán 9A");
        result.Items.Should().ContainSingle();
        result.Items[0].InvitationId.Should().Be(invitationId);
        result.Items[0].InviteLink.Should().Be("http://localhost:8081/join-class?token=token");
    }

    [Fact]
    public async Task UpdateInvitation_ValidInput_UpdatesEditableFields()
    {
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var classId = Guid.NewGuid();
        var invitationId = Guid.NewGuid();
        var expiresAt = new DateTime(2026, 8, 12, 0, 0, 0, DateTimeKind.Utc);
        var invitation = new ClassInvitation
        {
            InvitationId = invitationId,
            ClassId = classId,
            InviteCode = "12345678",
            InviteToken = "token",
            MaxUses = 5,
            UsedCount = 2,
            ExpiresAt = null,
            IsActive = false,
            CreatedByUserId = userId,
            CreatedAt = new DateTime(2026, 8, 11, 0, 0, 0, DateTimeKind.Utc)
        };

        SetupTeacherUser(userId, teacherId);
        _classRepositoryMock
            .Setup(x => x.GetByIdAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ClassEntity { ClassId = classId, TeacherId = teacherId, ClassName = "A" });
        _classRepositoryMock
            .Setup(x => x.GetInvitationByIdAsync(classId, invitationId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(invitation);
        _authLinkBuilderMock
            .Setup(x => x.BuildClassInvitationLink("token"))
            .Returns("http://localhost:8081/join-class?token=token");

        var result = await CreateSut(MockCurrentUser.CreateAuthenticated(userId).Object)
            .UpdateInvitationAsync(
                classId,
                invitationId,
                new UpdateClassInvitationInput(10, expiresAt, true));

        result.MaxUses.Should().Be(10);
        result.ExpiresAt.Should().Be(expiresAt);
        result.IsActive.Should().BeTrue();
        invitation.MaxUses.Should().Be(10);
        invitation.ExpiresAt.Should().Be(expiresAt);
        invitation.IsActive.Should().BeTrue();
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task UpdateInvitation_MaxUsesBelowUsedCount_ThrowsBadRequest()
    {
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var classId = Guid.NewGuid();
        var invitationId = Guid.NewGuid();

        SetupTeacherUser(userId, teacherId);
        _classRepositoryMock
            .Setup(x => x.GetByIdAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ClassEntity { ClassId = classId, TeacherId = teacherId, ClassName = "A" });
        _classRepositoryMock
            .Setup(x => x.GetInvitationByIdAsync(classId, invitationId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ClassInvitation
            {
                InvitationId = invitationId,
                ClassId = classId,
                UsedCount = 3,
                InviteToken = "token"
            });

        var act = () => CreateSut(MockCurrentUser.CreateAuthenticated(userId).Object)
            .UpdateInvitationAsync(
                classId,
                invitationId,
                new UpdateClassInvitationInput(2, null, true));

        await act.Should().ThrowAsync<BadRequestException>()
            .Where(exception => exception.Code == "ClassInvitation.MaxUsesBelowUsedCount");
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task JoinClass_ValidInvitation_CreatesActiveEnrollmentAndIncrementsUsedCount()
    {
        var userId = Guid.NewGuid();
        var studentId = Guid.NewGuid();
        var classId = Guid.NewGuid();
        var joinedAt = new DateTime(2026, 8, 11, 1, 2, 3, DateTimeKind.Utc);
        var invitation = new ClassInvitation
        {
            InvitationId = Guid.NewGuid(),
            ClassId = classId,
            InviteCode = "12345678",
            InviteToken = "token",
            IsActive = true,
            UsedCount = 1,
            MaxUses = 3,
            ExpiresAt = joinedAt.AddDays(1),
            Class = new ClassEntity
            {
                ClassId = classId,
                ClassName = "Toán 9A",
                Status = ClassStatus.Active.ToString()
            }
        };

        var classes = new Mock<IClassRepository>();
        classes.Setup(x => x.GetInvitationByCodeOrTokenAsync("12345678", It.IsAny<CancellationToken>()))
            .ReturnsAsync(invitation);
        classes.Setup(x => x.EnrollmentExistsAsync(classId, studentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        var users = new Mock<IUserRepository>();
        users.Setup(x => x.GetByIdWithProfilesAsync(userId, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new User
            {
                UserId = userId,
                StudentProfile = new StudentProfile { StudentId = studentId, UserId = userId }
            });

        var uow = new Mock<IUnitOfWork>();
        var dateTime = new Mock<IDateTime>();
        dateTime.Setup(x => x.UtcNow).Returns(joinedAt);
        var chat = CreateChatMock();

        var sut = CreateSut(
            classes.Object,
            users.Object,
            uow.Object,
            MockCurrentUser.CreateAuthenticated(userId).Object,
            dateTime: dateTime.Object,
            communication: chat.Object);

        var result = await sut.JoinClassAsync(new JoinClassInput(" 12345678 "));

        result.ClassId.Should().Be(classId);
        result.StudentId.Should().Be(studentId);
        result.ClassName.Should().Be("Toán 9A");
        result.EnrollmentStatus.Should().Be(ClassStudentStatus.Active.ToString());
        result.JoinedAt.Should().Be(joinedAt);
        invitation.UsedCount.Should().Be(2);

        classes.Verify(x => x.AddEnrollmentAsync(
            It.Is<ClassStudent>(enrollment =>
                enrollment.ClassId == classId &&
                enrollment.StudentId == studentId &&
                enrollment.Status == ClassStudentStatus.Active.ToString() &&
                enrollment.JoinedAt == joinedAt),
            It.IsAny<CancellationToken>()),
            Times.Once);
        uow.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        chat.Verify(
            x => x.OnStudentBecameActiveAsync(
                classId,
                userId,
                It.IsAny<Guid>(),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task JoinClass_ExpiredInvitation_ThrowsBadRequest()
    {
        var userId = Guid.NewGuid();
        var studentId = Guid.NewGuid();
        var now = new DateTime(2026, 8, 11, 1, 0, 0, DateTimeKind.Utc);

        var classes = new Mock<IClassRepository>();
        classes.Setup(x => x.GetInvitationByCodeOrTokenAsync("expired", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ClassInvitation
            {
                InviteCode = "expired",
                IsActive = true,
                ExpiresAt = now,
                Class = new ClassEntity { ClassId = Guid.NewGuid(), Status = ClassStatus.Active.ToString() }
            });

        var users = new Mock<IUserRepository>();
        users.Setup(x => x.GetByIdWithProfilesAsync(userId, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new User
            {
                UserId = userId,
                StudentProfile = new StudentProfile { StudentId = studentId, UserId = userId }
            });

        var dateTime = new Mock<IDateTime>();
        dateTime.Setup(x => x.UtcNow).Returns(now);

        var sut = CreateSut(
            classes.Object,
            users.Object,
            currentUser: MockCurrentUser.CreateAuthenticated(userId).Object,
            dateTime: dateTime.Object);

        var act = () => sut.JoinClassAsync(new JoinClassInput("expired"));

        var exception = await act.Should().ThrowAsync<BadRequestException>();
        exception.Which.Code.Should().Be("ClassInvitation.Expired");
    }

    [Fact]
    public async Task JoinClass_AlreadyEnrolled_ThrowsConflict()
    {
        var userId = Guid.NewGuid();
        var studentId = Guid.NewGuid();
        var classId = Guid.NewGuid();

        var classes = new Mock<IClassRepository>();
        classes.Setup(x => x.GetInvitationByCodeOrTokenAsync("12345678", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ClassInvitation
            {
                InviteCode = "12345678",
                IsActive = true,
                Class = new ClassEntity
                {
                    ClassId = classId,
                    Status = ClassStatus.Active.ToString()
                }
            });
        classes.Setup(x => x.GetEnrollmentForUpdateAsync(classId, studentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ClassStudent
            {
                ClassStudentId = Guid.NewGuid(),
                ClassId = classId,
                StudentId = studentId,
                JoinedAt = new DateTime(2026, 8, 1, 0, 0, 0, DateTimeKind.Utc),
                Status = ClassStudentStatus.Active.ToString()
            });

        var users = new Mock<IUserRepository>();
        users.Setup(x => x.GetByIdWithProfilesAsync(userId, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new User
            {
                UserId = userId,
                StudentProfile = new StudentProfile { StudentId = studentId, UserId = userId }
            });

        var sut = CreateSut(
            classes.Object,
            users.Object,
            currentUser: MockCurrentUser.CreateAuthenticated(userId).Object);

        var act = () => sut.JoinClassAsync(new JoinClassInput("12345678"));

        var exception = await act.Should().ThrowAsync<ConflictException>();
        exception.Which.Code.Should().Be("ClassStudent.AlreadyJoined");
    }

    [Fact]
    public async Task JoinClass_RemovedEnrollment_RestoresActiveAndOpensChat()
    {
        var userId = Guid.NewGuid();
        var studentId = Guid.NewGuid();
        var classId = Guid.NewGuid();
        var joinedAt = new DateTime(2026, 8, 11, 1, 2, 3, DateTimeKind.Utc);
        var existing = new ClassStudent
        {
            ClassStudentId = Guid.NewGuid(),
            ClassId = classId,
            StudentId = studentId,
            Status = ClassStudentStatus.Removed.ToString(),
            JoinedAt = joinedAt.AddDays(-10)
        };
        var invitation = new ClassInvitation
        {
            InvitationId = Guid.NewGuid(),
            ClassId = classId,
            InviteCode = "12345678",
            InviteToken = "token",
            IsActive = true,
            UsedCount = 1,
            Class = new ClassEntity
            {
                ClassId = classId,
                ClassName = "Toán 9A",
                Status = ClassStatus.Active.ToString()
            }
        };

        var classes = new Mock<IClassRepository>();
        classes.Setup(x => x.GetInvitationByCodeOrTokenAsync("12345678", It.IsAny<CancellationToken>()))
            .ReturnsAsync(invitation);
        classes.Setup(x => x.GetEnrollmentForUpdateAsync(classId, studentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(existing);

        var users = new Mock<IUserRepository>();
        users.Setup(x => x.GetByIdWithProfilesAsync(userId, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new User
            {
                UserId = userId,
                StudentProfile = new StudentProfile { StudentId = studentId, UserId = userId }
            });

        var uow = new Mock<IUnitOfWork>();
        var dateTime = new Mock<IDateTime>();
        dateTime.Setup(x => x.UtcNow).Returns(joinedAt);
        var chat = CreateChatMock();

        var result = await CreateSut(
            classes.Object,
            users.Object,
            uow.Object,
            MockCurrentUser.CreateAuthenticated(userId).Object,
            dateTime: dateTime.Object,
            communication: chat.Object)
            .JoinClassAsync(new JoinClassInput("12345678"));

        result.EnrollmentStatus.Should().Be(ClassStudentStatus.Active.ToString());
        result.ClassStudentId.Should().Be(existing.ClassStudentId);
        existing.Status.Should().Be(ClassStudentStatus.Active.ToString());
        existing.JoinedAt.Should().Be(joinedAt.AddDays(-10));
        existing.TuitionStartDate.Should().Be(DateOnly.FromDateTime(joinedAt.AddHours(7)));
        invitation.UsedCount.Should().Be(2);
        classes.Verify(
            x => x.AddEnrollmentAsync(It.IsAny<ClassStudent>(), It.IsAny<CancellationToken>()),
            Times.Never);
        chat.Verify(
            x => x.OnStudentBecameActiveAsync(
                classId,
                userId,
                existing.ClassStudentId,
                It.IsAny<CancellationToken>()),
            Times.Once);
        uow.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task JoinClass_RemovedEnrollment_RequireApproval_RestoresPendingWithoutChat()
    {
        var userId = Guid.NewGuid();
        var studentId = Guid.NewGuid();
        var classId = Guid.NewGuid();
        var existing = new ClassStudent
        {
            ClassStudentId = Guid.NewGuid(),
            ClassId = classId,
            StudentId = studentId,
            Status = ClassStudentStatus.Removed.ToString()
        };
        var invitation = new ClassInvitation
        {
            InviteCode = "12345678",
            IsActive = true,
            UsedCount = 0,
            Class = new ClassEntity
            {
                ClassId = classId,
                ClassName = "Toán 9A",
                Status = ClassStatus.Active.ToString(),
                ClassSettings = new ClassSettings
                {
                    ClassId = classId,
                    RequireStudentApproval = true
                }
            }
        };

        var classes = new Mock<IClassRepository>();
        classes.Setup(x => x.GetInvitationByCodeOrTokenAsync("12345678", It.IsAny<CancellationToken>()))
            .ReturnsAsync(invitation);
        classes.Setup(x => x.GetEnrollmentForUpdateAsync(classId, studentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(existing);

        var users = new Mock<IUserRepository>();
        users.Setup(x => x.GetByIdWithProfilesAsync(userId, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new User
            {
                UserId = userId,
                StudentProfile = new StudentProfile { StudentId = studentId, UserId = userId }
            });

        var chat = CreateChatMock();
        var result = await CreateSut(
            classes.Object,
            users.Object,
            currentUser: MockCurrentUser.CreateAuthenticated(userId).Object,
            communication: chat.Object)
            .JoinClassAsync(new JoinClassInput("12345678"));

        result.EnrollmentStatus.Should().Be(ClassStudentStatus.Pending.ToString());
        existing.Status.Should().Be(ClassStudentStatus.Pending.ToString());
        chat.Verify(
            x => x.OnStudentBecameActiveAsync(
                It.IsAny<Guid>(),
                It.IsAny<Guid>(),
                It.IsAny<Guid>(),
                It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task JoinClass_NonStudent_ThrowsForbidden()
    {
        var userId = Guid.NewGuid();
        var users = new Mock<IUserRepository>();
        users.Setup(x => x.GetByIdWithProfilesAsync(userId, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new User
            {
                UserId = userId,
                TeacherProfile = new TeacherProfile { TeacherId = Guid.NewGuid(), UserId = userId }
            });

        var sut = CreateSut(
            userRepository: users.Object,
            currentUser: MockCurrentUser.CreateAuthenticated(userId).Object);

        var act = () => sut.JoinClassAsync(new JoinClassInput("12345678"));

        await act.Should().ThrowAsync<ForbiddenException>()
            .WithMessage("Only students can join classes.");
    }

    [Fact]
    public async Task GetClassSettings_OwnerTeacher_Returns200WithSettings()
    {
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var subjectId = Guid.NewGuid();
        var classId = Guid.NewGuid();

        SetupTeacherUser(userId, teacherId);

        var classEntity = new ClassEntity
        {
            ClassId = classId,
            TeacherId = teacherId,
            SubjectId = subjectId,
            ClassName = "Toán 9A",
            ImageUrl = "/uploads/classes/abc.jpg",
            GradeLevel = ClassGradeLevels.Grade9,
            Description = "Lớp Toán nâng cao",
            FeeType = ClassFeeType.Monthly.ToString(),
            FeeAmount = 500000m,
            Status = ClassStatus.Active.ToString(),
            Subject = new Subject { SubjectId = subjectId, SubjectName = "Toán" },
            ClassSettings = new ClassSettings
            {
                ClassId = classId,
                RequireStudentApproval = true,
                AllowStudentLeave = false,
                AllowFeedActivity = true
            }
        };

        _classRepositoryMock
            .Setup(x => x.GetByIdWithDetailsAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(classEntity);

        var result = await CreateSut(MockCurrentUser.CreateAuthenticated(userId).Object)
            .GetClassSettingsAsync(classId);

        result.Should().NotBeNull();
        result.ClassId.Should().Be(classId);
        result.ClassName.Should().Be("Toán 9A");
        result.ImageUrl.Should().Be("/uploads/classes/abc.jpg");
        result.Subject.SubjectId.Should().Be(subjectId);
        result.Subject.SubjectName.Should().Be("Toán");
        result.GradeLevel.Should().Be("Grade9");
        result.Description.Should().Be("Lớp Toán nâng cao");
        result.FeeType.Should().Be("Monthly");
        result.FeeAmount.Should().Be(500000m);
        result.Status.Should().Be("Active");
        result.Settings.RequireStudentApproval.Should().BeTrue();
        result.Settings.AllowStudentLeave.Should().BeFalse();
        result.Settings.AllowFeedActivity.Should().BeTrue();
        result.Settings.SessionDurationMinutes.Should().Be(90);
    }

    [Fact]
    public async Task GetClassSettings_Student_ThrowsForbidden()
    {
        var userId = Guid.NewGuid();
        var studentId = Guid.NewGuid();
        var classId = Guid.NewGuid();

        SetupStudentUser(userId, studentId);

        var act = () => CreateSut(MockCurrentUser.CreateAuthenticated(userId).Object)
            .GetClassSettingsAsync(classId);

        await act.Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task GetClassSettings_OtherTeacher_ThrowsForbidden()
    {
        var userId = Guid.NewGuid();
        var currentTeacherId = Guid.NewGuid();
        var ownerTeacherId = Guid.NewGuid();
        var classId = Guid.NewGuid();

        SetupTeacherUser(userId, currentTeacherId);

        _classRepositoryMock
            .Setup(x => x.GetByIdWithDetailsAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ClassEntity { ClassId = classId, TeacherId = ownerTeacherId });

        var act = () => CreateSut(MockCurrentUser.CreateAuthenticated(userId).Object)
            .GetClassSettingsAsync(classId);

        await act.Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task GetClassSettings_NonexistentClass_ThrowsNotFound()
    {
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var classId = Guid.NewGuid();

        SetupTeacherUser(userId, teacherId);

        _classRepositoryMock
            .Setup(x => x.GetByIdWithDetailsAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((ClassEntity?)null);

        var act = () => CreateSut(MockCurrentUser.CreateAuthenticated(userId).Object)
            .GetClassSettingsAsync(classId);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task GetClassSettings_SoftDeletedClass_ThrowsNotFound()
    {
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var classId = Guid.NewGuid();

        SetupTeacherUser(userId, teacherId);

        _classRepositoryMock
            .Setup(x => x.GetByIdWithDetailsAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((ClassEntity?)null);

        var act = () => CreateSut(MockCurrentUser.CreateAuthenticated(userId).Object)
            .GetClassSettingsAsync(classId);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task UpdateClassSettings_OwnerUpdateSuccess_ReturnsUpdatedDto()
    {
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var subjectId = Guid.NewGuid();
        var classId = Guid.NewGuid();

        SetupTeacherUser(userId, teacherId);

        var existingClass = new ClassEntity
        {
            ClassId = classId,
            TeacherId = teacherId,
            SubjectId = subjectId,
            ClassName = "Toán 9A",
            NormalizedClassName = "TOÁN 9A",
            ImageUrl = "/old.jpg",
            GradeLevel = ClassGradeLevels.Grade9,
            Description = "Old desc",
            FeeType = "Free",
            FeeAmount = 0m,
            Status = "Active",
            Subject = new Subject { SubjectId = subjectId, SubjectName = "Toán" },
            ClassSettings = new ClassSettings { ClassId = classId }
        };

        _classRepositoryMock
            .Setup(x => x.GetByIdWithDetailsAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(existingClass);

        var input = new UpdateClassSettingsInput(
            ClassName: "Toán 9A nâng cao",
            ImageUrl: "/uploads/classes/new.jpg",
            GradeLevel: "Grade9",
            Description: "Lớp luyện thi Toán",
            FeeType: "Monthly",
            FeeAmount: 500000m,
            Status: "Active",
            Settings: new ClassSettingsInput(
                RequireStudentApproval: true,
                AllowStudentLeave: false,
                AllowFeedActivity: true,
                SessionDurationMinutes: 120));

        var result = await CreateSut(MockCurrentUser.CreateAuthenticated(userId).Object)
            .UpdateClassSettingsAsync(classId, input);

        result.ClassName.Should().Be("Toán 9A nâng cao");
        result.ImageUrl.Should().Be("/uploads/classes/new.jpg");
        result.FeeType.Should().Be("Monthly");
        result.FeeAmount.Should().Be(500000m);
        result.Settings.RequireStudentApproval.Should().BeTrue();
        result.Settings.AllowStudentLeave.Should().BeFalse();
        result.Settings.SessionDurationMinutes.Should().Be(120);

        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task UpdateClassSettings_NullImageUrl_AllowedAndSetToNull()
    {
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var subjectId = Guid.NewGuid();
        var classId = Guid.NewGuid();

        SetupTeacherUser(userId, teacherId);

        var existingClass = new ClassEntity
        {
            ClassId = classId,
            TeacherId = teacherId,
            SubjectId = subjectId,
            ClassName = "Toán 9A",
            NormalizedClassName = "TOÁN 9A",
            ImageUrl = "/old.jpg",
            GradeLevel = ClassGradeLevels.Grade9,
            Subject = new Subject { SubjectId = subjectId, SubjectName = "Toán" },
            ClassSettings = new ClassSettings { ClassId = classId }
        };

        _classRepositoryMock
            .Setup(x => x.GetByIdWithDetailsAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(existingClass);

        var input = new UpdateClassSettingsInput(
            ClassName: "Toán 9A",
            ImageUrl: null,
            GradeLevel: "Grade9",
            Description: null,
            FeeType: "Free",
            FeeAmount: 0m,
            Status: "Active",
            Settings: new ClassSettingsInput());

        var result = await CreateSut(MockCurrentUser.CreateAuthenticated(userId).Object)
            .UpdateClassSettingsAsync(classId, input);

        result.ImageUrl.Should().BeNull();
        existingClass.ImageUrl.Should().BeNull();
    }

    [Fact]
    public async Task UpdateClassSettings_FreeFeeTypeWithZeroFeeAmount_IsValid()
    {
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var subjectId = Guid.NewGuid();
        var classId = Guid.NewGuid();

        SetupTeacherUser(userId, teacherId);

        var existingClass = new ClassEntity
        {
            ClassId = classId,
            TeacherId = teacherId,
            SubjectId = subjectId,
            ClassName = "Toán 9A",
            NormalizedClassName = "TOÁN 9A",
            GradeLevel = ClassGradeLevels.Grade9,
            Subject = new Subject { SubjectId = subjectId, SubjectName = "Toán" },
            ClassSettings = new ClassSettings { ClassId = classId }
        };

        _classRepositoryMock
            .Setup(x => x.GetByIdWithDetailsAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(existingClass);

        var input = new UpdateClassSettingsInput(
            ClassName: "Toán 9A",
            ImageUrl: null,
            GradeLevel: "Grade9",
            Description: null,
            FeeType: "Free",
            FeeAmount: 0m,
            Status: "Active",
            Settings: new ClassSettingsInput());

        var result = await CreateSut(MockCurrentUser.CreateAuthenticated(userId).Object)
            .UpdateClassSettingsAsync(classId, input);

        result.FeeType.Should().Be("Free");
        result.FeeAmount.Should().Be(0m);
    }

    [Fact]
    public async Task UpdateClassSettings_FreeFeeTypeWithPositiveFeeAmount_ThrowsValidationError()
    {
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        SetupTeacherUser(userId, teacherId);

        var input = new UpdateClassSettingsInput(
            ClassName: "Toán 9A",
            ImageUrl: null,
            GradeLevel: "Grade9",
            Description: null,
            FeeType: "Free",
            FeeAmount: 500000m,
            Status: "Active",
            Settings: new ClassSettingsInput());

        var act = () => CreateSut(MockCurrentUser.CreateAuthenticated(userId).Object)
            .UpdateClassSettingsAsync(Guid.NewGuid(), input);

        await act.Should().ThrowAsync<TuteClass.Application.Common.Exceptions.ValidationException>();
    }

    [Theory]
    [InlineData("Free", -1)]
    [InlineData("Monthly", -1)]
    [InlineData("PerSession", -1)]
    public void UpdateClassSettings_NegativeFeeAmount_IsRejected(string feeType, int feeAmount)
    {
        var input = new UpdateClassSettingsInput(
            ClassName: "Toán 9A",
            ImageUrl: null,
            GradeLevel: "Grade9",
            Description: null,
            FeeType: feeType,
            FeeAmount: feeAmount,
            Status: "Active",
            Settings: new ClassSettingsInput());

        var result = _updateClassSettingsValidator.Validate(input);

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(error => error.PropertyName == nameof(UpdateClassSettingsInput.FeeAmount));
    }

    [Fact]
    public async Task UpdateClassSettings_MonthlyFeeTypeWithPositiveFeeAmount_IsValid()
    {
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var subjectId = Guid.NewGuid();
        var classId = Guid.NewGuid();

        SetupTeacherUser(userId, teacherId);

        var existingClass = new ClassEntity
        {
            ClassId = classId,
            TeacherId = teacherId,
            SubjectId = subjectId,
            ClassName = "Toán 9A",
            NormalizedClassName = "TOÁN 9A",
            GradeLevel = ClassGradeLevels.Grade9,
            Subject = new Subject { SubjectId = subjectId, SubjectName = "Toán" },
            ClassSettings = new ClassSettings { ClassId = classId }
        };

        _classRepositoryMock
            .Setup(x => x.GetByIdWithDetailsAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(existingClass);

        var input = new UpdateClassSettingsInput(
            ClassName: "Toán 9A",
            ImageUrl: null,
            GradeLevel: "Grade9",
            Description: null,
            FeeType: "Monthly",
            FeeAmount: 500000m,
            Status: "Active",
            Settings: new ClassSettingsInput());

        var result = await CreateSut(MockCurrentUser.CreateAuthenticated(userId).Object)
            .UpdateClassSettingsAsync(classId, input);

        result.FeeType.Should().Be("Monthly");
        result.FeeAmount.Should().Be(500000m);
    }

    [Fact]
    public async Task UpdateClassSettings_MonthlyFeeTypeWithZeroFeeAmount_ThrowsValidationError()
    {
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        SetupTeacherUser(userId, teacherId);

        var input = new UpdateClassSettingsInput(
            ClassName: "Toán 9A",
            ImageUrl: null,
            GradeLevel: "Grade9",
            Description: null,
            FeeType: "Monthly",
            FeeAmount: 0m,
            Status: "Active",
            Settings: new ClassSettingsInput());

        var act = () => CreateSut(MockCurrentUser.CreateAuthenticated(userId).Object)
            .UpdateClassSettingsAsync(Guid.NewGuid(), input);

        await act.Should().ThrowAsync<TuteClass.Application.Common.Exceptions.ValidationException>();
    }

    [Fact]
    public async Task UpdateClassSettings_PerSessionFeeTypeWithPositiveFeeAmount_IsValid()
    {
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var subjectId = Guid.NewGuid();
        var classId = Guid.NewGuid();

        SetupTeacherUser(userId, teacherId);
        _dateTimeMock.Setup(x => x.UtcNow).Returns(new DateTime(2026, 8, 11, 0, 0, 0, DateTimeKind.Utc));

        var existingClass = new ClassEntity
        {
            ClassId = classId,
            TeacherId = teacherId,
            SubjectId = subjectId,
            ClassName = "Toán 9A",
            NormalizedClassName = "TOÁN 9A",
            GradeLevel = ClassGradeLevels.Grade9,
            Subject = new Subject { SubjectId = subjectId, SubjectName = "Toán" },
            ClassSettings = new ClassSettings { ClassId = classId }
        };

        _classRepositoryMock
            .Setup(x => x.GetByIdWithDetailsAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(existingClass);

        var input = new UpdateClassSettingsInput(
            ClassName: "Toán 9A",
            ImageUrl: null,
            GradeLevel: "Grade9",
            Description: null,
            FeeType: "PerSession",
            FeeAmount: 150000m,
            Status: "Active",
            Settings: new ClassSettingsInput());

        var result = await CreateSut(MockCurrentUser.CreateAuthenticated(userId).Object)
            .UpdateClassSettingsAsync(classId, input);

        result.FeeType.Should().Be("PerSession");
        result.FeeAmount.Should().Be(150000m);
    }

    [Fact]
    public async Task UpdateClassSettings_PerSessionFeeTypeWithZeroFeeAmount_ThrowsValidationError()
    {
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        SetupTeacherUser(userId, teacherId);

        var input = new UpdateClassSettingsInput(
            ClassName: "Toán 9A",
            ImageUrl: null,
            GradeLevel: "Grade9",
            Description: null,
            FeeType: "PerSession",
            FeeAmount: 0m,
            Status: "Active",
            Settings: new ClassSettingsInput());

        var act = () => CreateSut(MockCurrentUser.CreateAuthenticated(userId).Object)
            .UpdateClassSettingsAsync(Guid.NewGuid(), input);

        await act.Should().ThrowAsync<TuteClass.Application.Common.Exceptions.ValidationException>();
    }

    [Fact]
    public async Task UpdateClassSettings_UnknownFeeType_ThrowsValidationError()
    {
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        SetupTeacherUser(userId, teacherId);

        var input = new UpdateClassSettingsInput(
            ClassName: "Toán 9A",
            ImageUrl: null,
            GradeLevel: "Grade9",
            Description: null,
            FeeType: "Perseesion",
            FeeAmount: 100000m,
            Status: "Active",
            Settings: new ClassSettingsInput());

        var act = () => CreateSut(MockCurrentUser.CreateAuthenticated(userId).Object)
            .UpdateClassSettingsAsync(Guid.NewGuid(), input);

        await act.Should().ThrowAsync<TuteClass.Application.Common.Exceptions.ValidationException>();
    }

    [Fact]
    public async Task UpdateClassSettings_ActiveStatus_IsValid()
    {
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var subjectId = Guid.NewGuid();
        var classId = Guid.NewGuid();

        SetupTeacherUser(userId, teacherId);

        var existingClass = new ClassEntity
        {
            ClassId = classId,
            TeacherId = teacherId,
            SubjectId = subjectId,
            ClassName = "Toán 9A",
            NormalizedClassName = "TOÁN 9A",
            GradeLevel = ClassGradeLevels.Grade9,
            Subject = new Subject { SubjectId = subjectId, SubjectName = "Toán" },
            ClassSettings = new ClassSettings { ClassId = classId }
        };

        _classRepositoryMock
            .Setup(x => x.GetByIdWithDetailsAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(existingClass);

        var input = new UpdateClassSettingsInput(
            ClassName: "Toán 9A",
            ImageUrl: null,
            GradeLevel: "Grade9",
            Description: null,
            FeeType: "Free",
            FeeAmount: 0m,
            Status: "Active",
            Settings: new ClassSettingsInput());

        var result = await CreateSut(MockCurrentUser.CreateAuthenticated(userId).Object)
            .UpdateClassSettingsAsync(classId, input);

        result.Status.Should().Be("Active");
    }

    [Fact]
    public async Task UpdateClassSettings_CompletedStatus_IsValid()
    {
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var subjectId = Guid.NewGuid();
        var classId = Guid.NewGuid();

        SetupTeacherUser(userId, teacherId);

        var existingClass = new ClassEntity
        {
            ClassId = classId,
            TeacherId = teacherId,
            SubjectId = subjectId,
            ClassName = "Toán 9A",
            NormalizedClassName = "TOÁN 9A",
            GradeLevel = ClassGradeLevels.Grade9,
            Subject = new Subject { SubjectId = subjectId, SubjectName = "Toán" },
            ClassSettings = new ClassSettings { ClassId = classId }
        };

        _classRepositoryMock
            .Setup(x => x.GetByIdWithDetailsAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(existingClass);

        var input = new UpdateClassSettingsInput(
            ClassName: "Toán 9A",
            ImageUrl: null,
            GradeLevel: "Grade9",
            Description: null,
            FeeType: "Free",
            FeeAmount: 0m,
            Status: "Completed",
            Settings: new ClassSettingsInput());

        var result = await CreateSut(MockCurrentUser.CreateAuthenticated(userId).Object)
            .UpdateClassSettingsAsync(classId, input);

        result.Status.Should().Be("Completed");
    }

    [Fact]
    public async Task UpdateClassSettings_UnknownStatus_ThrowsValidationError()
    {
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        SetupTeacherUser(userId, teacherId);

        var input = new UpdateClassSettingsInput(
            ClassName: "Toán 9A",
            ImageUrl: null,
            GradeLevel: "Grade9",
            Description: null,
            FeeType: "Free",
            FeeAmount: 0m,
            Status: "Archived",
            Settings: new ClassSettingsInput());

        var act = () => CreateSut(MockCurrentUser.CreateAuthenticated(userId).Object)
            .UpdateClassSettingsAsync(Guid.NewGuid(), input);

        await act.Should().ThrowAsync<TuteClass.Application.Common.Exceptions.ValidationException>();
    }

    [Fact]
    public async Task UpdateClassSettings_InvalidGradeLevel_ThrowsValidationError()
    {
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        SetupTeacherUser(userId, teacherId);

        var input = new UpdateClassSettingsInput(
            ClassName: "Toán 9A",
            ImageUrl: null,
            GradeLevel: "Grade99",
            Description: null,
            FeeType: "Free",
            FeeAmount: 0m,
            Status: "Active",
            Settings: new ClassSettingsInput());

        var act = () => CreateSut(MockCurrentUser.CreateAuthenticated(userId).Object)
            .UpdateClassSettingsAsync(Guid.NewGuid(), input);

        await act.Should().ThrowAsync<TuteClass.Application.Common.Exceptions.ValidationException>();
    }

    [Fact]
    public async Task UpdateClassSettings_SubjectIdCannotBeUpdated_AsNotInContract()
    {
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var originalSubjectId = Guid.NewGuid();
        var classId = Guid.NewGuid();

        SetupTeacherUser(userId, teacherId);

        var existingClass = new ClassEntity
        {
            ClassId = classId,
            TeacherId = teacherId,
            SubjectId = originalSubjectId,
            ClassName = "Toán 9A",
            NormalizedClassName = "TOÁN 9A",
            GradeLevel = ClassGradeLevels.Grade9,
            Subject = new Subject { SubjectId = originalSubjectId, SubjectName = "Toán" },
            ClassSettings = new ClassSettings { ClassId = classId }
        };

        _classRepositoryMock
            .Setup(x => x.GetByIdWithDetailsAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(existingClass);

        var input = new UpdateClassSettingsInput(
            ClassName: "Toán 9A Mới",
            ImageUrl: null,
            GradeLevel: "Grade9",
            Description: null,
            FeeType: "Free",
            FeeAmount: 0m,
            Status: "Active",
            Settings: new ClassSettingsInput());

        var result = await CreateSut(MockCurrentUser.CreateAuthenticated(userId).Object)
            .UpdateClassSettingsAsync(classId, input);

        existingClass.SubjectId.Should().Be(originalSubjectId);
        result.Subject.SubjectId.Should().Be(originalSubjectId);
    }

    [Fact]
    public async Task UpdateClassSettings_OtherTeacher_ThrowsForbidden()
    {
        var userId = Guid.NewGuid();
        var currentTeacherId = Guid.NewGuid();
        var ownerTeacherId = Guid.NewGuid();
        var classId = Guid.NewGuid();

        SetupTeacherUser(userId, currentTeacherId);

        _classRepositoryMock
            .Setup(x => x.GetByIdWithDetailsAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ClassEntity { ClassId = classId, TeacherId = ownerTeacherId });

        var input = new UpdateClassSettingsInput(
            ClassName: "Toán 9A",
            ImageUrl: null,
            GradeLevel: "Grade9",
            Description: null,
            FeeType: "Free",
            FeeAmount: 0m,
            Status: "Active",
            Settings: new ClassSettingsInput());

        var act = () => CreateSut(MockCurrentUser.CreateAuthenticated(userId).Object)
            .UpdateClassSettingsAsync(classId, input);

        await act.Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task DeleteClass_OwnerTeacher_SoftDeletesClass()
    {
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var classId = Guid.NewGuid();

        SetupTeacherUser(userId, teacherId);

        var classEntity = new ClassEntity
        {
            ClassId = classId,
            TeacherId = teacherId,
            IsDeleted = false
        };

        _classRepositoryMock
            .Setup(x => x.GetByIdAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(classEntity);

        await CreateSut(MockCurrentUser.CreateAuthenticated(userId).Object)
            .DeleteClassAsync(classId);

        classEntity.IsDeleted.Should().BeTrue();
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task DeleteClass_DoesNotHardDeleteRelatedRecords()
    {
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var classId = Guid.NewGuid();

        SetupTeacherUser(userId, teacherId);

        var classEntity = new ClassEntity
        {
            ClassId = classId,
            TeacherId = teacherId,
            IsDeleted = false,
            ClassSettings = new ClassSettings { ClassId = classId }
        };

        _classRepositoryMock
            .Setup(x => x.GetByIdAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(classEntity);

        await CreateSut(MockCurrentUser.CreateAuthenticated(userId).Object)
            .DeleteClassAsync(classId);

        classEntity.ClassSettings.Should().NotBeNull();
    }

    [Fact]
    public async Task DeleteClass_OtherTeacher_ThrowsForbidden()
    {
        var userId = Guid.NewGuid();
        var currentTeacherId = Guid.NewGuid();
        var ownerTeacherId = Guid.NewGuid();
        var classId = Guid.NewGuid();

        SetupTeacherUser(userId, currentTeacherId);

        _classRepositoryMock
            .Setup(x => x.GetByIdAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ClassEntity { ClassId = classId, TeacherId = ownerTeacherId });

        var act = () => CreateSut(MockCurrentUser.CreateAuthenticated(userId).Object)
            .DeleteClassAsync(classId);

        await act.Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task DeleteClass_Student_ThrowsForbidden()
    {
        var userId = Guid.NewGuid();
        var studentId = Guid.NewGuid();
        var classId = Guid.NewGuid();

        SetupStudentUser(userId, studentId);

        var act = () => CreateSut(MockCurrentUser.CreateAuthenticated(userId).Object)
            .DeleteClassAsync(classId);

        await act.Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task DeleteClass_NonexistentClass_ThrowsNotFound()
    {
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var classId = Guid.NewGuid();

        SetupTeacherUser(userId, teacherId);

        _classRepositoryMock
            .Setup(x => x.GetByIdAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((ClassEntity?)null);

        var act = () => CreateSut(MockCurrentUser.CreateAuthenticated(userId).Object)
            .DeleteClassAsync(classId);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task GetClassMembers_ActiveStudent_ReturnsMembers()
    {
        var studentUserId = Guid.NewGuid();
        var studentId = Guid.NewGuid();
        var teacherUserId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var classId = Guid.NewGuid();

        _userRepositoryMock
            .Setup(x => x.GetByIdWithProfilesAsync(studentUserId, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new User
            {
                UserId = studentUserId,
                FullName = "Học sinh A",
                StudentProfile = new StudentProfile { StudentId = studentId, UserId = studentUserId }
            });

        var classEntity = new ClassEntity
        {
            ClassId = classId,
            ClassName = "Lớp Toán 9A",
            TeacherId = teacherId,
            Teacher = new TeacherProfile
            {
                TeacherId = teacherId,
                UserId = teacherUserId,
                User = new User
                {
                    UserId = teacherUserId,
                    FullName = "Thầy Hùng",
                    AvatarUrl = "https://example.com/avatar.png"
                }
            }
        };

        _classRepositoryMock
            .Setup(x => x.GetByIdAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(classEntity);
        _classRepositoryMock
            .Setup(x => x.GetByIdWithDetailsAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(classEntity);
        _classRepositoryMock
            .Setup(x => x.ActiveEnrollmentExistsAsync(classId, studentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        _classRepositoryMock
            .Setup(x => x.GetEnrollmentsForClassAsync(
                classId,
                ClassStudentStatus.Active.ToString(),
                null,
                null,
                0,
                int.MaxValue,
                null,
                null,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync((
            [
                new ClassStudent
                {
                    ClassStudentId = Guid.NewGuid(),
                    ClassId = classId,
                    StudentId = studentId,
                    JoinedAt = new DateTime(2026, 8, 1, 0, 0, 0, DateTimeKind.Utc),
                    Status = ClassStudentStatus.Active.ToString(),
                    Student = new StudentProfile
                    {
                        StudentId = studentId,
                        User = new User
                        {
                            UserId = studentUserId,
                            FullName = "Học sinh A"
                        }
                    }
                }
            ], 1));

        var sut = CreateSut(
            classRepository: _classRepositoryMock.Object,
            userRepository: _userRepositoryMock.Object,
            currentUser: MockCurrentUser.CreateAuthenticated(studentUserId).Object);

        var result = await sut.GetClassMembersAsync(classId);

        result.ClassId.Should().Be(classId);
        result.ClassName.Should().Be("Lớp Toán 9A");
        result.Teacher.FullName.Should().Be("Thầy Hùng");
        result.Students.Should().HaveCount(1);
        result.Students[0].FullName.Should().Be("Học sinh A");
        result.TotalStudents.Should().Be(1);
    }

    [Fact]
    public async Task GetClassMembers_NonParticipant_ThrowsForbidden()
    {
        var userId = Guid.NewGuid();
        var studentId = Guid.NewGuid();
        var classId = Guid.NewGuid();

        _userRepositoryMock
            .Setup(x => x.GetByIdWithProfilesAsync(userId, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new User
            {
                UserId = userId,
                StudentProfile = new StudentProfile { StudentId = studentId, UserId = userId }
            });

        _classRepositoryMock
            .Setup(x => x.GetByIdAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ClassEntity { ClassId = classId, TeacherId = Guid.NewGuid() });
        _classRepositoryMock
            .Setup(x => x.ActiveEnrollmentExistsAsync(classId, studentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        var sut = CreateSut(
            classRepository: _classRepositoryMock.Object,
            userRepository: _userRepositoryMock.Object,
            currentUser: MockCurrentUser.CreateAuthenticated(userId).Object);

        var act = () => sut.GetClassMembersAsync(classId);

        await act.Should().ThrowAsync<ForbiddenException>()
            .WithMessage("You do not have access to this class.");
    }

    [Fact]
    public async Task GetClassGrades_TeacherOwner_ReturnsAllGradesEvenIfSettingIsFalse()
    {
        var teacherUserId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var classId = Guid.NewGuid();
        var student1Id = Guid.NewGuid();
        var student2Id = Guid.NewGuid();

        _userRepositoryMock
            .Setup(x => x.GetByIdWithProfilesAsync(teacherUserId, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new User
            {
                UserId = teacherUserId,
                TeacherProfile = new TeacherProfile { TeacherId = teacherId, UserId = teacherUserId }
            });

        var classEntity = new ClassEntity
        {
            ClassId = classId,
            TeacherId = teacherId,
            ClassName = "Lớp Hóa 10",
            ClassSettings = new ClassSettings
            {
                ClassId = classId,
            }
        };

        _classRepositoryMock
            .Setup(x => x.GetByIdAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(classEntity);
        _classRepositoryMock
            .Setup(x => x.GetByIdWithSettingsAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(classEntity);

        _classRepositoryMock
            .Setup(x => x.GetEnrollmentsForClassAsync(
                classId,
                ClassStudentStatus.Active.ToString(),
                null,
                null,
                0,
                int.MaxValue,
                null,
                null,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync((
            [
                new ClassStudent
                {
                    ClassStudentId = Guid.NewGuid(),
                    ClassId = classId,
                    StudentId = student1Id,
                    Status = ClassStudentStatus.Active.ToString(),
                    Student = new StudentProfile
                    {
                        StudentId = student1Id,
                        User = new User { UserId = Guid.NewGuid(), FullName = "Học sinh 1" }
                    }
                },
                new ClassStudent
                {
                    ClassStudentId = Guid.NewGuid(),
                    ClassId = classId,
                    StudentId = student2Id,
                    Status = ClassStudentStatus.Active.ToString(),
                    Student = new StudentProfile
                    {
                        StudentId = student2Id,
                        User = new User { UserId = Guid.NewGuid(), FullName = "Học sinh 2" }
                    }
                }
            ], 2));

        var sut = CreateSut(
            classRepository: _classRepositoryMock.Object,
            userRepository: _userRepositoryMock.Object,
            currentUser: MockCurrentUser.CreateAuthenticated(teacherUserId).Object);

        var result = await sut.GetClassGradesAsync(classId);

        result.ClassId.Should().Be(classId);
        result.Grades.Should().HaveCount(2);
        result.Grades.Select(g => g.StudentName).Should().Contain(["Học sinh 1", "Học sinh 2"]);
    }

    [Fact]
    public async Task RemoveStudentFromClass_HappyPath_SetsStatusToRemovedAndSaves()
    {
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var classId = Guid.NewGuid();
        var studentId = Guid.NewGuid();
        var now = new DateTime(2026, 8, 17, 10, 0, 0, DateTimeKind.Utc);
        var enrollment = CreateClassStudentMembership(
            classId,
            studentId,
            "Trần Văn B",
            "student_b@test.com",
            ClassStudentStatus.Active);

        SetupTeacherUser(userId, teacherId);
        _dateTimeMock.Setup(x => x.UtcNow).Returns(now);
        _classRepositoryMock
            .Setup(x => x.GetByIdAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ClassEntity
            {
                ClassId = classId,
                TeacherId = teacherId,
                ClassName = "Lớp Toán 9A"
            });
        _classRepositoryMock
            .Setup(x => x.GetEnrollmentForUpdateAsync(classId, studentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(enrollment);

        var result = await CreateSut(MockCurrentUser.CreateAuthenticated(userId).Object)
            .RemoveStudentFromClassAsync(classId, studentId);

        result.ClassId.Should().Be(classId);
        result.StudentId.Should().Be(studentId);
        result.ClassStudentId.Should().Be(enrollment.ClassStudentId);
        result.EnrollmentStatus.Should().Be(ClassStudentStatus.Removed.ToString());
        result.RemovedAt.Should().Be(now);

        enrollment.Status.Should().Be(ClassStudentStatus.Removed.ToString());
        // Mock UoW does not run the persistence audit interceptor.
        enrollment.UpdatedAt.Should().BeNull();
        enrollment.IsDeleted.Should().BeFalse();

        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task LeaveClass_ActiveStudent_SetsLeftAndClosesChatWithoutRevoke()
    {
        var userId = Guid.NewGuid();
        var studentId = Guid.NewGuid();
        var classId = Guid.NewGuid();
        var now = new DateTime(2026, 8, 17, 11, 0, 0, DateTimeKind.Utc);
        var enrollment = CreateClassStudentMembership(
            classId,
            studentId,
            "Minh Anh",
            "student@test.com",
            ClassStudentStatus.Active);

        SetupStudentUser(userId, studentId);
        _dateTimeMock.Setup(x => x.UtcNow).Returns(now);
        _classRepositoryMock
            .Setup(x => x.GetByIdWithSettingsAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ClassEntity
            {
                ClassId = classId,
                ClassName = "Toán 9A",
                Status = ClassStatus.Active.ToString(),
                ClassSettings = new ClassSettings { ClassId = classId, AllowStudentLeave = true }
            });
        _classRepositoryMock
            .Setup(x => x.GetEnrollmentForUpdateAsync(classId, studentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(enrollment);

        var chat = CreateChatMock();
        var result = await CreateSut(MockCurrentUser.CreateAuthenticated(userId).Object, chat.Object)
            .LeaveClassAsync(classId);

        result.EnrollmentStatus.Should().Be(ClassStudentStatus.Left.ToString());
        result.LeftAt.Should().Be(now);
        enrollment.Status.Should().Be(ClassStudentStatus.Left.ToString());
        chat.Verify(
            x => x.OnStudentLeftAsync(classId, userId, It.IsAny<CancellationToken>()),
            Times.Once);
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task LeaveClass_WhenNotAllowed_ThrowsConflict()
    {
        var userId = Guid.NewGuid();
        var studentId = Guid.NewGuid();
        var classId = Guid.NewGuid();
        var enrollment = CreateClassStudentMembership(
            classId,
            studentId,
            "Minh Anh",
            "student@test.com",
            ClassStudentStatus.Active);

        SetupStudentUser(userId, studentId);
        _classRepositoryMock
            .Setup(x => x.GetByIdWithSettingsAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ClassEntity
            {
                ClassId = classId,
                ClassSettings = new ClassSettings { ClassId = classId, AllowStudentLeave = false }
            });
        _classRepositoryMock
            .Setup(x => x.GetEnrollmentForUpdateAsync(classId, studentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(enrollment);

        var act = () => CreateSut(MockCurrentUser.CreateAuthenticated(userId).Object)
            .LeaveClassAsync(classId);

        var exception = await act.Should().ThrowAsync<ConflictException>();
        exception.Which.Code.Should().Be("ClassStudent.LeaveNotAllowed");
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task RemoveStudentFromClass_TeacherDoesNotOwnClass_ThrowsForbidden()
    {
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var otherTeacherId = Guid.NewGuid();
        var classId = Guid.NewGuid();
        var studentId = Guid.NewGuid();

        SetupTeacherUser(userId, teacherId);
        _classRepositoryMock
            .Setup(x => x.GetByIdAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ClassEntity
            {
                ClassId = classId,
                TeacherId = otherTeacherId,
                ClassName = "Lớp Toán 9A"
            });

        var act = () => CreateSut(MockCurrentUser.CreateAuthenticated(userId).Object)
            .RemoveStudentFromClassAsync(classId, studentId);

        await act.Should().ThrowAsync<ForbiddenException>()
            .WithMessage("You can only view students for your own classes.");
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task RemoveStudentFromClass_EnrollmentNotFound_ThrowsNotFound()
    {
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var classId = Guid.NewGuid();
        var studentId = Guid.NewGuid();

        SetupTeacherUser(userId, teacherId);
        _classRepositoryMock
            .Setup(x => x.GetByIdAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ClassEntity
            {
                ClassId = classId,
                TeacherId = teacherId,
                ClassName = "Lớp Toán 9A"
            });
        _classRepositoryMock
            .Setup(x => x.GetEnrollmentForUpdateAsync(classId, studentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((ClassStudent?)null);

        var act = () => CreateSut(MockCurrentUser.CreateAuthenticated(userId).Object)
            .RemoveStudentFromClassAsync(classId, studentId);

        await act.Should().ThrowAsync<NotFoundException>();
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task RemoveStudentFromClass_AlreadyRemoved_ThrowsConflict()
    {
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var classId = Guid.NewGuid();
        var studentId = Guid.NewGuid();
        var enrollment = CreateClassStudentMembership(
            classId,
            studentId,
            "Trần Văn B",
            "student_b@test.com",
            ClassStudentStatus.Removed);

        SetupTeacherUser(userId, teacherId);
        _classRepositoryMock
            .Setup(x => x.GetByIdAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ClassEntity
            {
                ClassId = classId,
                TeacherId = teacherId,
                ClassName = "Lớp Toán 9A"
            });
        _classRepositoryMock
            .Setup(x => x.GetEnrollmentForUpdateAsync(classId, studentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(enrollment);

        var act = () => CreateSut(MockCurrentUser.CreateAuthenticated(userId).Object)
            .RemoveStudentFromClassAsync(classId, studentId);

        var ex = await act.Should().ThrowAsync<ConflictException>();
        ex.Which.Code.Should().Be("ClassStudent.AlreadyRemoved");
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData(ClassStudentStatus.Pending)]
    [InlineData(ClassStudentStatus.Rejected)]
    [InlineData(ClassStudentStatus.Left)]
    public async Task RemoveStudentFromClass_NotActive_ThrowsConflict(ClassStudentStatus nonActiveStatus)
    {
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var classId = Guid.NewGuid();
        var studentId = Guid.NewGuid();
        var enrollment = CreateClassStudentMembership(
            classId,
            studentId,
            "Trần Văn B",
            "student_b@test.com",
            nonActiveStatus);

        SetupTeacherUser(userId, teacherId);
        _classRepositoryMock
            .Setup(x => x.GetByIdAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ClassEntity
            {
                ClassId = classId,
                TeacherId = teacherId,
                ClassName = "Lớp Toán 9A"
            });
        _classRepositoryMock
            .Setup(x => x.GetEnrollmentForUpdateAsync(classId, studentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(enrollment);

        var act = () => CreateSut(MockCurrentUser.CreateAuthenticated(userId).Object)
            .RemoveStudentFromClassAsync(classId, studentId);

        var ex = await act.Should().ThrowAsync<ConflictException>();
        ex.Which.Code.Should().Be("ClassStudent.NotActive");
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    private static ClassService CreateSut(
        IClassRepository? classRepository = null,
        IUserRepository? userRepository = null,
        IUnitOfWork? unitOfWork = null,
        ICurrentUser? currentUser = null,
        ISecureTokenGenerator? tokenGenerator = null,
        IAuthLinkBuilder? authLinkBuilder = null,
        IDateTime? dateTime = null,
        ICommunicationService? communication = null)
    {
        var defaultDateTime = new Mock<IDateTime>();
        defaultDateTime.Setup(x => x.UtcNow).Returns(new DateTime(2026, 8, 11, 0, 0, 0, DateTimeKind.Utc));
        dateTime ??= defaultDateTime.Object;

        return new ClassService(
            classRepository ?? Mock.Of<IClassRepository>(),
            Mock.Of<ISubjectRepository>(),
            userRepository ?? Mock.Of<IUserRepository>(),
            unitOfWork ?? Mock.Of<IUnitOfWork>(),
            currentUser ?? MockCurrentUser.CreateAuthenticated(Guid.NewGuid()).Object,
            Mock.Of<IFileStorage>(),
            new CreateClassInputValidator(),
            new UploadClassImageInputValidator(),
            new GenerateClassInvitationValidator(dateTime),
            new UpdateClassInvitationValidator(dateTime),
            new JoinClassInputValidator(),
            new CreateClassNoteInputValidator(),
            new UpdateClassNoteInputValidator(),
            new CreateClassTodoInputValidator(),
            new UpdateClassTodoInputValidator(),
            new UpdateClassSettingsInputValidator(),
            new ChangeStudentClassInputValidator(),
            tokenGenerator ?? Mock.Of<ISecureTokenGenerator>(),
            authLinkBuilder ?? Mock.Of<IAuthLinkBuilder>(),
            dateTime,
            Mock.Of<ILogger<ClassService>>(),
            Mock.Of<INotificationOutboxWriter>(),
            communication ?? CreateChatMock().Object);
    }

    private static Mock<ICommunicationService> CreateChatMock()
    {
        var mock = new Mock<ICommunicationService>();
        mock.Setup(x => x.OnStudentBecameActiveAsync(
                It.IsAny<Guid>(),
                It.IsAny<Guid>(),
                It.IsAny<Guid>(),
                It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        mock.Setup(x => x.OnStudentRemovedAsync(
                It.IsAny<Guid>(),
                It.IsAny<Guid>(),
                It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        mock.Setup(x => x.OnStudentTransferredAsync(
                It.IsAny<Guid>(),
                It.IsAny<Guid>(),
                It.IsAny<Guid>(),
                It.IsAny<Guid>(),
                It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        mock.Setup(x => x.OnStudentLeftAsync(
                It.IsAny<Guid>(),
                It.IsAny<Guid>(),
                It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        return mock;
    }
}
