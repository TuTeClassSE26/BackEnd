using FluentAssertions;
using Moq;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.Subjects;
using TuteClass.Application.Services.Subjects.Models;
using TuteClass.Domain.Entities.Subjects;
using TuteClass.Domain.Entities.Users;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.UnitTests.Services.Subjects;

public sealed class SubjectServiceTests
{
    private static readonly DateTime Now = new(2026, 11, 14, 8, 0, 0, DateTimeKind.Utc);

    private readonly Mock<ISubjectRepository> _subjects = new();
    private readonly Mock<IUserRepository> _users = new();
    private readonly Mock<IUnitOfWork> _unitOfWork = new();
    private readonly Mock<ICurrentUser> _currentUser = new();
    private readonly Mock<IDateTime> _clock = new();
    private readonly Guid _userId = Guid.NewGuid();

    public SubjectServiceTests()
    {
        _clock.SetupGet(c => c.UtcNow).Returns(Now);
        _currentUser.SetupGet(c => c.UserId).Returns(_userId);
    }

    private SubjectService CreateSut()
        => new(_subjects.Object, _users.Object, _unitOfWork.Object, _currentUser.Object, _clock.Object);

    [Fact]
    public async Task CreateSubject_NormalizesNameAndDefaultsToActive()
    {
        Subject? added = null;
        _subjects.Setup(r => r.Add(It.IsAny<Subject>())).Callback<Subject>(s => added = s);

        var result = await CreateSut().CreateSubjectAsync(new CreateSubjectInput("  Toán   Học ", null, null));

        result.SubjectName.Should().Be("Toán Học");
        result.NormalizedName.Should().Be("toan hoc");
        result.Status.Should().Be(nameof(SubjectStatus.Active));
        added.Should().NotBeNull();
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task CreateSubject_DuplicateName_ThrowsConflict()
    {
        _subjects.Setup(r => r.GetByNormalizedNameAsync("toan", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Subject { SubjectId = Guid.NewGuid(), NormalizedName = "toan" });

        var act = () => CreateSut().CreateSubjectAsync(new CreateSubjectInput("Toán", null, null));

        await act.Should().ThrowAsync<ConflictException>();
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData(" TOÁN ", "toan")]
    [InlineData("Địa  Lý", "dia ly")]
    [InlineData("Hóa học", "hoa hoc")]
    public async Task CreateSubject_AccentedOrUpperCaseName_MatchesSeededNormalizedName(string input, string seeded)
    {
        _subjects.Setup(r => r.GetByNormalizedNameAsync(seeded, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Subject { SubjectId = Guid.NewGuid(), NormalizedName = seeded });

        var act = () => CreateSut().CreateSubjectAsync(new CreateSubjectInput(input, null, null));

        await act.Should().ThrowAsync<ConflictException>();
        _subjects.Verify(r => r.Add(It.IsAny<Subject>()), Times.Never);
    }

    [Theory]
    [InlineData("Unknown")]
    [InlineData("1")]
    public async Task CreateSubject_InvalidStatus_ThrowsBadRequest(string status)
    {
        var act = () => CreateSut().CreateSubjectAsync(new CreateSubjectInput("Toán", null, status));

        await act.Should().ThrowAsync<BadRequestException>();
    }

    [Fact]
    public async Task UpdateSubject_RenameToExistingName_ThrowsConflict()
    {
        var id = Guid.NewGuid();
        _subjects.Setup(r => r.GetByIdAsync(id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Subject { SubjectId = id, SubjectName = "Văn", NormalizedName = "van" });
        _subjects.Setup(r => r.GetByNormalizedNameAsync("toan", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Subject { SubjectId = Guid.NewGuid(), NormalizedName = "toan" });

        var act = () => CreateSut().UpdateSubjectAsync(id, new UpdateSubjectInput("Toán", null, "Active"));

        await act.Should().ThrowAsync<ConflictException>();
    }

    [Fact]
    public async Task DeleteSubject_UsedByClasses_ThrowsConflict()
    {
        var id = Guid.NewGuid();
        _subjects.Setup(r => r.GetByIdAsync(id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Subject { SubjectId = id });
        _subjects.Setup(r => r.CountClassesAsync(id, It.IsAny<CancellationToken>())).ReturnsAsync(2);

        var act = () => CreateSut().DeleteSubjectAsync(id);

        await act.Should().ThrowAsync<ConflictException>();
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task DeleteSubject_Unused_SoftDeletes()
    {
        var id = Guid.NewGuid();
        var subject = new Subject { SubjectId = id };
        _subjects.Setup(r => r.GetByIdAsync(id, It.IsAny<CancellationToken>())).ReturnsAsync(subject);

        var result = await CreateSut().DeleteSubjectAsync(id);

        result.Should().BeTrue();
        subject.IsDeleted.Should().BeTrue();
        subject.DeletedAt.Should().Be(Now);
        subject.DeletedByUserId.Should().Be(_userId);
    }

    [Fact]
    public async Task CreateSubjectRequest_NotTeacher_ThrowsForbidden()
    {
        var act = () => CreateSut().CreateSubjectRequestAsync(new CreateSubjectRequestInput("Toán", null));

        await act.Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task CreateSubjectRequest_AlreadyPending_ThrowsConflict()
    {
        var teacher = new TeacherProfile { TeacherId = Guid.NewGuid(), User = new User { FullName = "T", Email = "t@x.vn" } };
        _users.Setup(r => r.GetTeacherProfileByUserIdAsync(_userId, It.IsAny<CancellationToken>())).ReturnsAsync(teacher);
        _subjects.Setup(r => r.HasPendingSubjectRequestAsync(teacher.TeacherId, "toan", It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        var act = () => CreateSut().CreateSubjectRequestAsync(new CreateSubjectRequestInput("Toán", null));

        await act.Should().ThrowAsync<ConflictException>();
    }

    [Fact]
    public async Task ApproveSubjectRequest_CreatesSubjectAndSavesOnce()
    {
        var request = new SubjectRequest
        {
            SubjectRequestId = Guid.NewGuid(),
            SubjectName = "Tin học",
            NormalizedName = "tin hoc",
            Status = nameof(SubjectRequestStatus.Pending)
        };
        _subjects.Setup(r => r.GetSubjectRequestByIdAsync(request.SubjectRequestId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(request);
        Subject? added = null;
        _subjects.Setup(r => r.Add(It.IsAny<Subject>())).Callback<Subject>(s => added = s);

        var result = await CreateSut().ApproveSubjectRequestAsync(request.SubjectRequestId);

        result.Should().BeTrue();
        added.Should().NotBeNull();
        request.Status.Should().Be(nameof(SubjectRequestStatus.Approved));
        request.ApprovedSubjectId.Should().Be(added!.SubjectId);
        request.ReviewedByAdminId.Should().Be(_userId);
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ApproveSubjectRequest_ExistingSubject_ReusesIt()
    {
        var existing = new Subject { SubjectId = Guid.NewGuid(), NormalizedName = "tin hoc" };
        var request = new SubjectRequest
        {
            SubjectRequestId = Guid.NewGuid(),
            NormalizedName = "tin hoc",
            Status = nameof(SubjectRequestStatus.Pending)
        };
        _subjects.Setup(r => r.GetSubjectRequestByIdAsync(request.SubjectRequestId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(request);
        _subjects.Setup(r => r.GetByNormalizedNameAsync("tin hoc", It.IsAny<CancellationToken>())).ReturnsAsync(existing);

        await CreateSut().ApproveSubjectRequestAsync(request.SubjectRequestId);

        request.ApprovedSubjectId.Should().Be(existing.SubjectId);
        _subjects.Verify(r => r.Add(It.IsAny<Subject>()), Times.Never);
    }

    [Fact]
    public async Task RejectSubjectRequest_AlreadyReviewed_ReturnsFalse()
    {
        var request = new SubjectRequest { SubjectRequestId = Guid.NewGuid(), Status = nameof(SubjectRequestStatus.Approved) };
        _subjects.Setup(r => r.GetSubjectRequestByIdAsync(request.SubjectRequestId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(request);

        var result = await CreateSut().RejectSubjectRequestAsync(request.SubjectRequestId, "note");

        result.Should().BeFalse();
        request.Status.Should().Be(nameof(SubjectRequestStatus.Approved));
    }

    [Theory]
    [InlineData(0, 10)]
    [InlineData(1, 0)]
    [InlineData(1, 101)]
    public async Task GetPagedSubjects_InvalidPaging_ThrowsBadRequest(int page, int pageSize)
    {
        var act = () => CreateSut().GetPagedSubjectsAsync(page, pageSize, null, null);

        await act.Should().ThrowAsync<BadRequestException>();
    }
}
