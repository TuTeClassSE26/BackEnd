namespace TuteClass.Application.Services.Schedules;

/// <summary>
/// Absence rate is measured against every non-cancelled session of the class, not only the sessions already held.
/// </summary>
public static class AbsencePolicy
{
    public static readonly IReadOnlyList<int> StudentMilestonePercents = [10, 15, 20, 25];
    public const int TeacherThresholdPercent = 25;

    public static int? HighestReachedMilestone(int absentCount, int totalSessions)
    {
        if (totalSessions <= 0 || absentCount <= 0)
        {
            return null;
        }

        int? reached = null;
        foreach (var milestone in StudentMilestonePercents)
        {
            if (absentCount * 100 >= milestone * totalSessions)
            {
                reached = milestone;
            }
        }

        return reached;
    }

    public static bool ExceedsTeacherThreshold(int absentCount, int totalSessions)
        => totalSessions > 0 && absentCount * 100 > TeacherThresholdPercent * totalSessions;
}
