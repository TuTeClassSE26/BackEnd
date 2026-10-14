using TuteClass.Domain.Enums;

namespace TuteClass.Domain.Entities.Classes;

public class ClassSettings
{
    public Guid ClassId { get; set; }

    public int TuitionCycleMonths { get; set; } = 1;

    public int TuitionCycleSessions { get; set; } = 8;

    public int TuitionStartMonth { get; set; } = 1;

    public DateOnly? TuitionStartDate { get; set; }

    public DateOnly? TuitionEndDate { get; set; }

    public bool TuitionPerSessionPricing { get; set; }

    public DateTime? TuitionEffectiveFrom { get; set; }

    public bool RequireStudentApproval { get; set; } = false;

    public bool AllowStudentLeave { get; set; } = true;

    public bool AllowFeedActivity { get; set; } = true;

    /// <summary>
    /// Length of one class session in minutes. Used by the teaching calendar and Create/Edit Session validation.
    /// </summary>
    public int SessionDurationMinutes { get; set; } = TeachingScheduleDefaults.DefaultSessionDurationMinutes;

    public ClassEntity Class { get; set; } = null!;
}
