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
    public const string ScheduleDeleted = "schedule.deleted";
    public const string AssignmentPublished = "assignment.published";
    public const string LearningPathPublished = "learning_path.published";
    public const string LearningPathNeedsSupport = "learning_path.needs_support";
    public const string LearningPathCompleted = "learning_path.completed";
    public const string SessionMaterialAdded = "session.material.added";
    public const string AssignmentDueSoon = "assignment.due_soon";
    public const string AssignmentDeadlinePassed = "assignment.deadline_passed";
    public const string AssignmentGraded = "assignment.graded";
    public const string SubmissionSubmitted = "submission.submitted";
    public const string ChatMentioned = "chat.mentioned";
    public const string SessionCommentCreated = "session.comment.created";
    public const string AttendanceAbsenceWarning = "attendance.absence_warning";
    public const string AttendanceAbsenceExceeded = "attendance.absence_exceeded";
    public const string ClassCompleted = "class.completed";
    public const string ClassCancelled = "class.cancelled";
    public const string ClassReopened = "class.reopened";
}
