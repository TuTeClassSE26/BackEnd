using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using TuteClass.Domain.Entities.Subjects;
using TuteClass.Domain.Entities.Users;
using TuteClass.Domain.Enums;
using TuteClass.Infrastructure.Persistence;
using TuteClass.Infrastructure.Persistence.Seeders;
using TuteClass.Infrastructure.Services;

namespace TuteClass.Application.UnitTests.Infrastructure.Persistence.Seeders;

public sealed class TeacherTwoSeederTests
{
    private const string TestPassword = "unit-test-teacher2-pw";
    private static readonly Guid ToanSubjectId = Guid.NewGuid();

    [Fact]
    public async Task SeedAsync_WithoutPassword_UsesDemoPassword()
    {
        await using var db = await CreateDbContextAsync();

        await CreateSut(password: null).SeedAsync(db, CancellationToken.None);

        (await db.Users.CountAsync()).Should().Be(21);
        var hashes = await db.Users.Select(u => u.PasswordHash!).ToListAsync();
        hashes.Should().OnlyContain(h => new PasswordHasher().Verify(SeedConstants.DemoPassword, h));
    }

    [Fact]
    public async Task SeedAsync_WithTooShortPassword_CreatesNothing()
    {
        await using var db = await CreateDbContextAsync();

        await CreateSut("short").SeedAsync(db, CancellationToken.None);

        (await db.Users.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task SeedAsync_CreatesTeacherClassAndStudentsWithHandoffIds()
    {
        await using var db = await CreateDbContextAsync();

        await CreateSut(TestPassword).SeedAsync(db, CancellationToken.None);

        var teacher = await db.Users.SingleAsync(u => u.UserId == TeacherTwoSeedData.TeacherUserId);
        teacher.Email.Should().Be("teacher2@tuteclass.local");
        teacher.RoleId.Should().Be(RoleNames.TeacherRoleId);
        teacher.EmailVerified.Should().BeTrue();
        teacher.Provider.Should().Be(AuthProvider.Local.ToString());
        teacher.Status.Should().Be(UserStatus.Active.ToString());
        new PasswordHasher().Verify(TestPassword, teacher.PasswordHash!).Should().BeTrue();

        var teacherSubject = await db.TeacherSubjects.SingleAsync();
        teacherSubject.TeacherSubjectId.Should().Be(TeacherTwoSeedData.TeacherSubjectToanId);
        teacherSubject.TeacherId.Should().Be(TeacherTwoSeedData.TeacherProfileId);
        teacherSubject.SubjectId.Should().Be(ToanSubjectId);
        teacherSubject.IsPrimary.Should().BeTrue();

        var cls = await db.Classes.Include(c => c.ClassSettings).SingleAsync();
        cls.ClassId.Should().Be(TeacherTwoSeedData.ClassId);
        cls.TeacherId.Should().Be(TeacherTwoSeedData.TeacherProfileId);
        cls.SubjectId.Should().Be(ToanSubjectId);
        cls.NormalizedClassName.Should().Be("TOÁN 9C");
        cls.GradeLevel.Should().Be("Grade9");
        cls.ClassSettings.Should().NotBeNull();

        (await db.Users.CountAsync(u => u.RoleId == RoleNames.StudentRoleId)).Should().Be(20);
        (await db.StudentProfiles.CountAsync()).Should().Be(20);
        var memberships = await db.ClassStudents.ToListAsync();
        memberships.Should().HaveCount(20);
        memberships.Should().OnlyContain(cs =>
            cs.ClassId == TeacherTwoSeedData.ClassId
            && cs.Status == ClassStudentStatus.Active.ToString()
            && cs.JoinedAt == TeacherTwoSeedData.JoinedAtUtc);
        memberships.Select(cs => cs.ClassStudentId)
            .Should().BeEquivalentTo(TeacherTwoSeedData.Students.Select(s => s.ClassStudentId));
    }

    [Fact]
    public async Task SeedAsync_RunTwice_DoesNotDuplicate()
    {
        await using var db = await CreateDbContextAsync();
        var sut = CreateSut(TestPassword);

        await sut.SeedAsync(db, CancellationToken.None);
        await sut.SeedAsync(db, CancellationToken.None);

        (await db.Users.CountAsync()).Should().Be(21);
        (await db.Classes.CountAsync()).Should().Be(1);
        (await db.ClassStudents.CountAsync()).Should().Be(20);
    }

    [Fact]
    public async Task SeedAsync_EmailTakenByAnotherAccount_CreatesNothing()
    {
        await using var db = await CreateDbContextAsync();
        db.Users.Add(new User
        {
            UserId = Guid.NewGuid(),
            RoleId = RoleNames.StudentRoleId,
            FullName = "Existing",
            Email = "student25@tuteclass.local",
            Provider = AuthProvider.Local.ToString(),
            Status = UserStatus.Active.ToString()
        });
        await db.SaveChangesAsync();

        await CreateSut(TestPassword).SeedAsync(db, CancellationToken.None);

        (await db.Users.CountAsync()).Should().Be(1);
        (await db.Classes.CountAsync()).Should().Be(0);
    }

    private static TeacherTwoSeeder CreateSut(string? password)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                [TeacherTwoSeedData.PasswordConfigKey] = password
            })
            .Build();
        return new TeacherTwoSeeder(
            new PasswordHasher(),
            configuration,
            NullLogger<TeacherTwoSeeder>.Instance);
    }

    private static async Task<ApplicationDbContext> CreateDbContextAsync()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        var db = new ApplicationDbContext(options);
        db.Roles.AddRange(
            new Role { RoleId = RoleNames.TeacherRoleId, RoleName = RoleNames.Teacher },
            new Role { RoleId = RoleNames.StudentRoleId, RoleName = RoleNames.Student });
        db.Subjects.Add(new Subject
        {
            SubjectId = ToanSubjectId,
            SubjectName = "Toán",
            NormalizedName = "toan",
            Status = SubjectStatus.Active.ToString()
        });
        await db.SaveChangesAsync();
        return db;
    }
}
