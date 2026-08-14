using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using TuteClass.Domain.Entities.Classes;
using TuteClass.Domain.Enums;
using TuteClass.Infrastructure.Persistence;
using TuteClass.Infrastructure.Repositories;

namespace TuteClass.Application.UnitTests.Infrastructure.Repositories;

public sealed class ClassRepositoryTests
{
    private static ApplicationDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;

        return new ApplicationDbContext(options);
    }

    [Fact]
    public async Task GetOwnedClassesWithStudentCountsAsync_StatusNull_ReturnsAllActiveAndCompleted_ExcludesSoftDeleted()
    {
        await using var db = CreateDbContext();
        var teacherId = Guid.NewGuid();
        var otherTeacherId = Guid.NewGuid();

        var activeClass = new ClassEntity
        {
            ClassId = Guid.NewGuid(),
            TeacherId = teacherId,
            ClassName = "Active Class",
            Status = ClassStatus.Active.ToString(),
            CreatedAt = DateTime.UtcNow.AddHours(-2),
            IsDeleted = false
        };

        var completedClass = new ClassEntity
        {
            ClassId = Guid.NewGuid(),
            TeacherId = teacherId,
            ClassName = "Completed Class",
            Status = ClassStatus.Completed.ToString(),
            CreatedAt = DateTime.UtcNow.AddHours(-1),
            IsDeleted = false
        };

        var deletedClass = new ClassEntity
        {
            ClassId = Guid.NewGuid(),
            TeacherId = teacherId,
            ClassName = "Deleted Class",
            Status = ClassStatus.Active.ToString(),
            CreatedAt = DateTime.UtcNow,
            IsDeleted = true
        };

        var otherTeacherClass = new ClassEntity
        {
            ClassId = Guid.NewGuid(),
            TeacherId = otherTeacherId,
            ClassName = "Other Teacher Class",
            Status = ClassStatus.Active.ToString(),
            CreatedAt = DateTime.UtcNow,
            IsDeleted = false
        };

        db.Classes.AddRange(activeClass, completedClass, deletedClass, otherTeacherClass);
        await db.SaveChangesAsync();

        var repository = new ClassRepository(db);

        var result = await repository.GetOwnedClassesWithStudentCountsAsync(teacherId, status: null);

        result.Should().HaveCount(2);
        result[0].ClassName.Should().Be("Completed Class");
        result[0].Status.Should().Be("Completed");
        result[1].ClassName.Should().Be("Active Class");
        result[1].Status.Should().Be("Active");
        result.Select(x => x.ClassName).Should().NotContain("Deleted Class");
        result.Select(x => x.ClassName).Should().NotContain("Other Teacher Class");
    }

    [Fact]
    public async Task GetOwnedClassesWithStudentCountsAsync_StatusActive_ReturnsActiveClassesOnly()
    {
        await using var db = CreateDbContext();
        var teacherId = Guid.NewGuid();

        var activeClass = new ClassEntity
        {
            ClassId = Guid.NewGuid(),
            TeacherId = teacherId,
            ClassName = "Active Class",
            Status = ClassStatus.Active.ToString(),
            CreatedAt = DateTime.UtcNow.AddHours(-1),
            IsDeleted = false
        };

        var completedClass = new ClassEntity
        {
            ClassId = Guid.NewGuid(),
            TeacherId = teacherId,
            ClassName = "Completed Class",
            Status = ClassStatus.Completed.ToString(),
            CreatedAt = DateTime.UtcNow,
            IsDeleted = false
        };

        db.Classes.AddRange(activeClass, completedClass);
        await db.SaveChangesAsync();

        var repository = new ClassRepository(db);

        var result = await repository.GetOwnedClassesWithStudentCountsAsync(teacherId, status: "Active");

        result.Should().HaveCount(1);
        result[0].ClassName.Should().Be("Active Class");
        result[0].Status.Should().Be("Active");
    }

    [Fact]
    public async Task GetOwnedClassesWithStudentCountsAsync_StatusCompleted_ReturnsCompletedClassesOnly()
    {
        await using var db = CreateDbContext();
        var teacherId = Guid.NewGuid();

        var activeClass = new ClassEntity
        {
            ClassId = Guid.NewGuid(),
            TeacherId = teacherId,
            ClassName = "Active Class",
            Status = ClassStatus.Active.ToString(),
            CreatedAt = DateTime.UtcNow.AddHours(-1),
            IsDeleted = false
        };

        var completedClass = new ClassEntity
        {
            ClassId = Guid.NewGuid(),
            TeacherId = teacherId,
            ClassName = "Completed Class",
            Status = ClassStatus.Completed.ToString(),
            CreatedAt = DateTime.UtcNow,
            IsDeleted = false
        };

        db.Classes.AddRange(activeClass, completedClass);
        await db.SaveChangesAsync();

        var repository = new ClassRepository(db);

        var result = await repository.GetOwnedClassesWithStudentCountsAsync(teacherId, status: "Completed");

        result.Should().HaveCount(1);
        result[0].ClassName.Should().Be("Completed Class");
        result[0].Status.Should().Be("Completed");
    }

    [Fact]
    public async Task GetOwnedClassesWithStudentCountsAsync_StudentCountsAndPendingCountsAreAccurate()
    {
        await using var db = CreateDbContext();
        var teacherId = Guid.NewGuid();
        var classId = Guid.NewGuid();

        var classEntity = new ClassEntity
        {
            ClassId = classId,
            TeacherId = teacherId,
            ClassName = "Math 101",
            Status = ClassStatus.Active.ToString(),
            CreatedAt = DateTime.UtcNow,
            ClassStudents = new List<ClassStudent>
            {
                new() { StudentId = Guid.NewGuid(), Status = ClassStudentStatus.Active.ToString() },
                new() { StudentId = Guid.NewGuid(), Status = ClassStudentStatus.Active.ToString() },
                new() { StudentId = Guid.NewGuid(), Status = ClassStudentStatus.Pending.ToString() },
                new() { StudentId = Guid.NewGuid(), Status = "Dropped" }
            }
        };

        db.Classes.Add(classEntity);
        await db.SaveChangesAsync();

        var repository = new ClassRepository(db);

        var result = await repository.GetOwnedClassesWithStudentCountsAsync(teacherId, status: null);

        result.Should().HaveCount(1);
        result[0].StudentCount.Should().Be(2);
        result[0].PendingApprovalCount.Should().Be(1);
    }
}
