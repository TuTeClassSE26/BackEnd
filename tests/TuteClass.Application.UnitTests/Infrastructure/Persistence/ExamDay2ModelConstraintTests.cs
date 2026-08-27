using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using TuteClass.Domain.Entities.Assignments;
using TuteClass.Domain.Entities.Classes;
using TuteClass.Domain.Entities.ExamImports;
using TuteClass.Domain.Entities.Subjects;
using TuteClass.Domain.Entities.Users;
using TuteClass.Domain.Enums;
using TuteClass.Infrastructure.Persistence;
using TuteClass.Infrastructure.Repositories;

namespace TuteClass.Application.UnitTests.Infrastructure.Persistence;

public sealed class ExamDay2ModelConstraintTests
{
    [Fact]
    public void Model_ContainsRequiredDay2ConcurrencyAndUniquenessGuards()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase($"day2-model-{Guid.NewGuid()}")
            .Options;
        using var context = new ApplicationDbContext(options);

        var attemptType = context.Model.FindEntityType(typeof(AssignmentAttempt))!;
        attemptType.FindProperty(nameof(AssignmentAttempt.ConcurrencyToken))!
            .IsConcurrencyToken.Should().BeTrue();
        attemptType.FindProperty(nameof(AssignmentAttempt.ExpiresAt)).Should().NotBeNull();
        var activeAttemptIndex = attemptType.GetIndexes().Single(index =>
            index.Name == "UX_AssignmentAttempts_Active_AssignmentId_StudentId");
        activeAttemptIndex.IsUnique.Should().BeTrue();
        activeAttemptIndex.GetFilter().Should().Contain("InProgress");

        var answerType = context.Model.FindEntityType(typeof(StudentAnswer))!;
        answerType.GetIndexes().Single(index =>
            index.GetDatabaseName() == "UX_StudentAnswers_AttemptId_QuestionId")
            .IsUnique.Should().BeTrue();

        var correctionType = context.Model.FindEntityType(typeof(ExamImportQuestionCorrection))!;
        correctionType.GetIndexes().Single(index =>
            index.GetDatabaseName() == "IX_ExamImportQuestionCorrections_JobId_QuestionId")
            .IsUnique.Should().BeTrue();

        var importJobType = context.Model.FindEntityType(typeof(ExamImportJob))!;
        importJobType.GetIndexes().Single(index =>
            index.GetDatabaseName() == "UX_ExamImportJobs_AssignmentId")
            .IsUnique.Should().BeTrue();
        var publicationForeignKey = importJobType.GetForeignKeys().Single(foreignKey =>
            foreignKey.Properties.Single().Name == nameof(ExamImportJob.AssignmentId));
        publicationForeignKey.PrincipalEntityType.ClrType.Should().Be(typeof(Assignment));
        publicationForeignKey.IsUnique.Should().BeTrue();
    }

    [Fact]
    public async Task PublishedExamQuery_ReturnsOnlyPublishedExamsForActiveEnrollment()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase($"day2-student-isolation-{Guid.NewGuid()}")
            .Options;
        await using var context = new ApplicationDbContext(options);
        var studentId = Guid.NewGuid();
        var enrolledClassId = Guid.NewGuid();
        var otherClassId = Guid.NewGuid();
        var subject = new Subject
        {
            SubjectId = Guid.NewGuid(),
            SubjectName = "Math"
        };
        var enrolledClass = new ClassEntity
        {
            ClassId = enrolledClassId,
            ClassName = "Enrolled class",
            SubjectId = subject.SubjectId,
            Subject = subject
        };
        var otherClass = new ClassEntity
        {
            ClassId = otherClassId,
            ClassName = "Other class",
            SubjectId = subject.SubjectId,
            Subject = subject
        };
        var student = new StudentProfile
        {
            StudentId = studentId,
            UserId = Guid.NewGuid()
        };
        context.Subjects.Add(subject);
        context.Classes.AddRange(enrolledClass, otherClass);
        context.StudentProfiles.Add(student);
        var membership = new ClassStudent
        {
            ClassId = enrolledClassId,
            StudentId = studentId,
            Status = ClassStudentStatus.Active.ToString(),
            Class = enrolledClass,
            Student = student
        };
        enrolledClass.ClassStudents.Add(membership);
        student.ClassStudents.Add(membership);
        context.ClassStudents.Add(membership);

        var visibleExam = new Assignment
        {
            AssignmentId = Guid.NewGuid(),
            ClassId = enrolledClassId,
            Class = enrolledClass,
            Title = "Visible",
            IsExam = true,
            Status = AssignmentStatuses.Published
        };
        context.Assignments.AddRange(
            visibleExam,
            new Assignment
            {
                AssignmentId = Guid.NewGuid(),
                ClassId = enrolledClassId,
                Class = enrolledClass,
                Title = "Draft",
                IsExam = true,
                Status = AssignmentStatuses.Draft
            },
            new Assignment
            {
                AssignmentId = Guid.NewGuid(),
                ClassId = otherClassId,
                Class = otherClass,
                Title = "Unassigned",
                IsExam = true,
                Status = AssignmentStatuses.Published
            });
        await context.SaveChangesAsync();

        (await context.Assignments.CountAsync()).Should().Be(3);
        (await context.ClassStudents.AnyAsync(classStudent =>
            classStudent.ClassId == enrolledClassId &&
            classStudent.StudentId == studentId &&
            classStudent.Status == ClassStudentStatus.Active.ToString())).Should().BeTrue();
        (await context.Assignments.AnyAsync(assignment =>
            assignment.AssignmentId == visibleExam.AssignmentId &&
            assignment.IsExam &&
            assignment.Status == AssignmentStatuses.Published &&
            assignment.Class.ClassStudents.Any(classStudent =>
                classStudent.StudentId == studentId &&
                !classStudent.IsDeleted &&
                classStudent.Status == ClassStudentStatus.Active.ToString()))).Should().BeTrue();

        var result = await new AssignmentRepository(context)
            .GetPublishedExamsForStudentAsync(studentId);

        result.Should().ContainSingle(exam => exam.AssignmentId == visibleExam.AssignmentId);
    }
}
