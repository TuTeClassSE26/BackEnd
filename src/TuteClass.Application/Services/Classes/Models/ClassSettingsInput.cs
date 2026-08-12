namespace TuteClass.Application.Services.Classes.Models;

public record ClassSettingsInput(
    bool RequireStudentApproval = false,
    bool AllowStudentLeave = true,
    bool AllowStudentViewGrades = false,
    bool AllowFeedActivity = true);
