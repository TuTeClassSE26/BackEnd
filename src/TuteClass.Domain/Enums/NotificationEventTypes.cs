namespace TuteClass.Domain.Enums;

public static class NotificationEventTypes
{
    public const string MembershipRequested = "membership.requested";
    public const string MembershipApproved = "membership.approved";
    public const string MembershipRejected = "membership.rejected";
    public const string ScheduleCreated = "schedule.created";
    public const string ScheduleUpdated = "schedule.updated";
    public const string ScheduleCancelled = "schedule.cancelled";
    public const string ScheduleRestored = "schedule.restored";
    public const string AssignmentPublished = "assignment.published";
    public const string SubmissionSubmitted = "submission.submitted";
    public const string ChatMentioned = "chat.mentioned";
}
