using FluentAssertions;
using Moq;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.ClassTerms;
using TuteClass.Application.Services.ClassTerms.Models;
using TuteClass.Domain.Entities.Users;
using TuteClass.Domain.Entities.Classes;

namespace TuteClass.Application.UnitTests.Services.ClassTerms;

public sealed class ClassTermServiceTests
{
    private readonly Mock<IClassTermRepository> _terms = new();
    private readonly Mock<IUserRepository> _users = new();
    private readonly Mock<IUnitOfWork> _unitOfWork = new();
    private readonly Mock<ICurrentUser> _currentUser = new();
    private readonly Guid _userId = Guid.NewGuid();
    private readonly Guid _teacherId = Guid.NewGuid();

    public ClassTermServiceTests()
    {
        _currentUser.SetupGet(c => c.IsAuthenticated).Returns(true);
        _currentUser.SetupGet(c => c.UserId).Returns(_userId);
        _users.Setup(u => u.GetTeacherProfileByUserIdAsync(_userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TeacherProfile { TeacherId = _teacherId });
        _unitOfWork.Setup(u => u.ExecuteInTransactionAsync(It.IsAny<Func<CancellationToken, Task>>(), It.IsAny<CancellationToken>()))
            .Returns((Func<CancellationToken, Task> op, CancellationToken ct) => op(ct));
    }

    private ClassTermService CreateSut() => new(_terms.Object, _users.Object, _unitOfWork.Object, _currentUser.Object);

    [Fact]
    public async Task Create_TrimsNameAndPersistsForCurrentTeacher()
    {
        ClassTerm? added = null;
        _terms.Setup(t => t.AddAsync(It.IsAny<ClassTerm>(), It.IsAny<CancellationToken>()))
            .Callback<ClassTerm, CancellationToken>((t, _) => added = t).Returns(Task.CompletedTask);

        var result = await CreateSut().CreateAsync(new SaveClassTermInput("  Học kỳ 1  ", new DateOnly(2026, 9, 5), null));

        result.Name.Should().Be("Học kỳ 1");
        added!.TeacherId.Should().Be(_teacherId);
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Create_RejectsDuplicateName()
    {
        _terms.Setup(t => t.ExistsByNormalizedNameAsync(_teacherId, It.IsAny<string>(), null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        var act = () => CreateSut().CreateAsync(new SaveClassTermInput("Hè", new DateOnly(2026, 6, 1), null));

        (await act.Should().ThrowAsync<ConflictException>()).Which.Code.Should().Be("ClassTerm.DuplicateName");
    }

    [Theory]
    [InlineData("", "2026-09-01", null)]
    [InlineData("Kỳ", "2026-09-01", "2026-08-01")]
    public async Task Create_RejectsInvalidInput(string name, string start, string? end)
    {
        var act = () => CreateSut().CreateAsync(new SaveClassTermInput(
            name, DateOnly.Parse(start), end is null ? null : DateOnly.Parse(end)));

        await act.Should().ThrowAsync<BadRequestException>();
    }

    [Fact]
    public async Task Delete_UnassignsClassesAndSoftDeletesTerm()
    {
        var term = new ClassTerm { TermId = Guid.NewGuid(), TeacherId = _teacherId, Name = "Hè" };
        _terms.Setup(t => t.GetOwnedAsync(term.TermId, _teacherId, It.IsAny<CancellationToken>())).ReturnsAsync(term);
        _terms.Setup(t => t.UnassignClassesAsync(term.TermId, It.IsAny<CancellationToken>())).ReturnsAsync(3);

        var result = await CreateSut().DeleteAsync(term.TermId);

        result.UnassignedClassCount.Should().Be(3);
        term.IsDeleted.Should().BeTrue();
    }

    [Fact]
    public async Task Delete_OfAnotherTeachersTerm_IsNotFound()
    {
        _terms.Setup(t => t.GetOwnedAsync(It.IsAny<Guid>(), _teacherId, It.IsAny<CancellationToken>())).ReturnsAsync((ClassTerm?)null);

        var act = () => CreateSut().DeleteAsync(Guid.NewGuid());

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task AssignClass_RejectsTermOwnedBySomeoneElse()
    {
        var classEntity = new ClassEntity { ClassId = Guid.NewGuid(), TeacherId = _teacherId };
        _terms.Setup(t => t.GetOwnedClassAsync(classEntity.ClassId, _teacherId, It.IsAny<CancellationToken>())).ReturnsAsync(classEntity);
        _terms.Setup(t => t.GetOwnedAsync(It.IsAny<Guid>(), _teacherId, It.IsAny<CancellationToken>())).ReturnsAsync((ClassTerm?)null);

        var act = () => CreateSut().AssignClassAsync(classEntity.ClassId, Guid.NewGuid());

        await act.Should().ThrowAsync<NotFoundException>();
        classEntity.TermId.Should().BeNull();
    }

    [Fact]
    public async Task AssignClass_SetsAndClearsTerm()
    {
        var term = new ClassTerm { TermId = Guid.NewGuid(), TeacherId = _teacherId };
        var classEntity = new ClassEntity { ClassId = Guid.NewGuid(), TeacherId = _teacherId };
        _terms.Setup(t => t.GetOwnedClassAsync(classEntity.ClassId, _teacherId, It.IsAny<CancellationToken>())).ReturnsAsync(classEntity);
        _terms.Setup(t => t.GetOwnedAsync(term.TermId, _teacherId, It.IsAny<CancellationToken>())).ReturnsAsync(term);

        var sut = CreateSut();
        await sut.AssignClassAsync(classEntity.ClassId, term.TermId);
        classEntity.TermId.Should().Be(term.TermId);

        await sut.AssignClassAsync(classEntity.ClassId, null);
        classEntity.TermId.Should().BeNull();
    }
}
