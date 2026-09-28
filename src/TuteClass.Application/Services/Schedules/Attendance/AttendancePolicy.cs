using TuteClass.Domain.Entities.Schedules;
namespace TuteClass.Application.Services.Schedules.Attendance;

public static class AttendancePolicy
{
    public static string? LockReason(ClassSession session, bool opened, DateTime now)
    {
        if (session.IsDeleted || session.Status == "Cancelled") return "Cancelled";
        if (now < session.StartDateTime) return "NotStarted";
        if (now >= session.EndDateTime.AddHours(24)) return "Expired";
        if (session.Status == "Completed" && now < session.EndDateTime) return "Completed";
        if (!opened && now >= session.EndDateTime) return "NeverOpened";
        return null;
    }
}
