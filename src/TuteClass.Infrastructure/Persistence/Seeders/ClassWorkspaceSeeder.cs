using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace TuteClass.Infrastructure.Persistence.Seeders;

/// <summary>
/// Seeds class notes (teacher) and personal todos for Overview demos.
/// </summary>
public sealed class ClassWorkspaceSeeder(ILogger<ClassWorkspaceSeeder> logger) : IDataSeeder
{
    public int Order => 45;

    public async Task SeedAsync(ApplicationDbContext db, CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;

        await AddNoteIfMissing(
            db,
            SeedConstants.ClassNoteToan1Id,
            SeedConstants.ClassToan9Id,
            "Luôn làm bài tập trước khi đến lớp.",
            now.AddDays(-7),
            cancellationToken);
        await AddNoteIfMissing(
            db,
            SeedConstants.ClassNoteToan2Id,
            SeedConstants.ClassToan9Id,
            "Thứ 6 đi học để làm kiểm tra chương 4.",
            now.AddDays(-3),
            cancellationToken);
        await AddNoteIfMissing(
            db,
            SeedConstants.ClassNoteToan3Id,
            SeedConstants.ClassToan9Id,
            "Cân nhắc nộp bài đúng hạn hơn mỗi tuần.",
            now.AddDays(-1),
            cancellationToken);

        await AddTodoIfMissing(
            db,
            SeedConstants.ClassTodoTeacherToan1Id,
            SeedConstants.ClassToan9Id,
            SeedConstants.TeacherUserId,
            "Chấm bài kiểm tra chương 3",
            isCompleted: true,
            dueAt: null,
            now.AddDays(-5),
            cancellationToken);
        await AddTodoIfMissing(
            db,
            SeedConstants.ClassTodoTeacherToan2Id,
            SeedConstants.ClassToan9Id,
            SeedConstants.TeacherUserId,
            "Chuẩn bị slide bài mới",
            isCompleted: false,
            dueAt: now.Date.AddDays(2),
            now.AddDays(-2),
            cancellationToken);
        await AddTodoIfMissing(
            db,
            SeedConstants.ClassTodoStudent1Toan1Id,
            SeedConstants.ClassToan9Id,
            SeedConstants.Student1UserId,
            "Ôn hình học chương 4",
            isCompleted: false,
            dueAt: now.Date.AddDays(1),
            now.AddDays(-2),
            cancellationToken);
        await AddTodoIfMissing(
            db,
            SeedConstants.ClassTodoStudent1Toan2Id,
            SeedConstants.ClassToan9Id,
            SeedConstants.Student1UserId,
            "Nộp bài tập tuần 18",
            isCompleted: true,
            dueAt: null,
            now.AddDays(-4),
            cancellationToken);

        await db.SaveChangesAsync(cancellationToken);
        logger.LogInformation("ClassWorkspaceSeeder: demo notes and todos ready.");
    }

    private static async Task AddNoteIfMissing(
        ApplicationDbContext db,
        Guid noteId,
        Guid classId,
        string content,
        DateTime createdAt,
        CancellationToken cancellationToken)
    {
        var exists = await db.ClassNotes.AnyAsync(n => n.ClassNoteId == noteId, cancellationToken);
        if (exists)
        {
            return;
        }

        db.ClassNotes.Add(new ClassNote
        {
            ClassNoteId = noteId,
            ClassId = classId,
            Content = content,
            CreatedByUserId = SeedConstants.TeacherUserId,
            CreatedAt = createdAt
        });
    }

    private static async Task AddTodoIfMissing(
        ApplicationDbContext db,
        Guid todoId,
        Guid classId,
        Guid ownerUserId,
        string title,
        bool isCompleted,
        DateTime? dueAt,
        DateTime createdAt,
        CancellationToken cancellationToken)
    {
        var exists = await db.ClassTodos.AnyAsync(t => t.ClassTodoId == todoId, cancellationToken);
        if (exists)
        {
            return;
        }

        db.ClassTodos.Add(new ClassTodo
        {
            ClassTodoId = todoId,
            ClassId = classId,
            OwnerUserId = ownerUserId,
            Title = title,
            IsCompleted = isCompleted,
            DueAt = dueAt,
            CreatedAt = createdAt
        });
    }
}
