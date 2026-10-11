using TuteClass.Domain.Enums;

namespace TuteClass.API.Contracts.Classes;

public record ClassSettingsRequest(
    bool RequireStudentApproval = false,
    bool AllowStudentLeave = true,
    bool AllowStudentViewGrades = false,
    bool AllowFeedActivity = true,
    int SessionDurationMinutes = TeachingScheduleDefaults.DefaultSessionDurationMinutes,
    int TuitionCycleMonths = 1,
    int TuitionStartMonth = 1,
    int TuitionCycleSessions = 8, bool TuitionPerSessionPricing = false);
