using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.Classes.Models;

public record ClassSettingsInput(
    bool RequireStudentApproval = false,
    bool AllowStudentLeave = true,
    bool AllowFeedActivity = true,
    int SessionDurationMinutes = TeachingScheduleDefaults.DefaultSessionDurationMinutes,
    int TuitionCycleMonths = 1,
    int TuitionStartMonth = 1,
    int TuitionCycleSessions = 8,
    bool TuitionPerSessionPricing = false,
    DateOnly? TuitionStartDate = null,
    DateOnly? TuitionEndDate = null);
