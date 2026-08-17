namespace TuteClass.Application.Services.Classes.Models;

public record ClassSettingsDto(
    bool RequireStudentApproval,
    bool AllowStudentLeave,
    bool AllowStudentViewGrades,
    bool AllowFeedActivity,
    int SessionDurationMinutes);
