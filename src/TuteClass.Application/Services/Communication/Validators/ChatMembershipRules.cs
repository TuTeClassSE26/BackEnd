using TuteClass.Domain.Entities.Communication;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.Communication.Validators;

public static class ChatMembershipRules
{
    public static bool CanRead(IEnumerable<ChatMembershipPeriod> periods)
        => periods.Any(period => period.HistoryRevokedAt is null);

    public static bool HasOpenPeriod(IEnumerable<ChatMembershipPeriod> periods)
        => periods.Any(period => period.HistoryRevokedAt is null && period.EndSequence is null);

    public static bool IsSequenceVisible(IEnumerable<ChatMembershipPeriod> periods, long sequence)
        => periods.Any(period =>
            period.HistoryRevokedAt is null
            && sequence >= period.StartSequence
            && (period.EndSequence is null || sequence < period.EndSequence));

    public static long MaxVisibleSequence(IEnumerable<ChatMembershipPeriod> periods, long lastSequence)
    {
        long max = 0;
        foreach (var period in periods)
        {
            if (period.HistoryRevokedAt is not null || period.StartSequence > lastSequence)
            {
                continue;
            }

            var endExclusive = period.EndSequence ?? lastSequence + 1;
            var periodMax = Math.Min(lastSequence, endExclusive - 1);
            if (periodMax > max)
            {
                max = periodMax;
            }
        }

        return max;
    }

    public static bool ClassAllowsSend(string classStatus)
        => string.Equals(classStatus, ClassStatus.Active.ToString(), StringComparison.Ordinal);

    public static bool EnrollmentIsActive(string? status)
        => string.Equals(status, ClassStudentStatus.Active.ToString(), StringComparison.Ordinal);
}
