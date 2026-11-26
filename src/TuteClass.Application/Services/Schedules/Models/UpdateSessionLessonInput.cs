namespace TuteClass.Application.Services.Schedules.Models;

/// <summary>Lesson information of a session edited by the class teacher. Blank values are stored as empty.</summary>
public sealed record UpdateSessionLessonInput(
    string? Title,
    string? ContentSummary,
    string? TeacherNote);
