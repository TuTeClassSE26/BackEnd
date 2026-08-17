using TuteClass.Domain.Enums;

namespace TuteClass.API.Contracts.Classes;

public record ClassSettingsRequest(
    bool RequireStudentApproval = false,
    bool AllowStudentLeave = true,
    bool AllowStudentViewGrades = false,
    bool AllowFeedActivity = true,
    int SessionDurationMinutes = TeachingScheduleDefaults.DefaultSessionDurationMinutes);
