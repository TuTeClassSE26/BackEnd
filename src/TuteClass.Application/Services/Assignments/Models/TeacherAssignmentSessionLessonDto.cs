namespace TuteClass.Application.Services.Assignments.Models;

public sealed record TeacherAssignmentSessionLessonDto(
    Guid LessonId,
    int? LessonNumber,
    string Title);
