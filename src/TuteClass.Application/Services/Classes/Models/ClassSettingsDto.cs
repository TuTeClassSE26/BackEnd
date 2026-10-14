namespace TuteClass.Application.Services.Classes.Models;

public record ClassSettingsDto(
    bool RequireStudentApproval,
    bool AllowStudentLeave,
    bool AllowFeedActivity,
    int SessionDurationMinutes,
    int TuitionCycleMonths = 1,
    int TuitionStartMonth = 1,
    int TuitionCycleSessions = 8, bool TuitionPerSessionPricing = false, DateOnly? TuitionStartDate = null, DateOnly? TuitionEndDate = null,
    DateTime? TuitionEffectiveFrom = null);
