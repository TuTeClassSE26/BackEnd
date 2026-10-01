using TuteClass.Domain.Entities.Schedules;
namespace TuteClass.Application.Services.Schedules.Validators;

public static class AttendancePolicy
{
    public static string? LockReason(ClassSession session, bool opened, DateTime now)
    {
        if (session.IsDeleted || session.Status == "Cancelled") return "Cancelled";
        if (now < session.StartDateTime) return "NotStarted";
        if (session.Status == "Completed" && now < session.EndDateTime) return "Completed";
        if (!opened && now >= session.EndDateTime) return "NeverOpened";
        return null;
    }
}
