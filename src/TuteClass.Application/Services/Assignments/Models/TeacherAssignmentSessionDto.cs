namespace TuteClass.Application.Services.Assignments.Models;

public sealed record TeacherAssignmentSessionDto(
    Guid SessionId,
    DateTime StartDateTime,
    DateTime EndDateTime,
    string Status,
    TeacherAssignmentSessionLessonDto? Lesson);
