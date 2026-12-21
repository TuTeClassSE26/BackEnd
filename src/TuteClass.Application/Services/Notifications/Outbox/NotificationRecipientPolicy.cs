using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.Notifications.Outbox;

public static class NotificationRecipientPolicy
{
    public static IReadOnlyList<Guid> FilterEligible(
        string eventType,
        IReadOnlyList<Guid> snapshotUserIds,
        Guid? teacherUserId,
        IReadOnlyCollection<Guid> activeStudentUserIds)
    {
        var snapshot = snapshotUserIds
            .Where(id => id != Guid.Empty)
            .Distinct()
            .ToHashSet();

        return eventType switch
        {
            NotificationEventTypes.MembershipRequested => Intersect(snapshot, teacherUserId is null ? [] : [teacherUserId.Value]),
            NotificationEventTypes.MembershipApproved or NotificationEventTypes.MembershipRejected
                => snapshot.ToList(),
            NotificationEventTypes.ScheduleCreated or NotificationEventTypes.ScheduleUpdated
                or NotificationEventTypes.ScheduleCancelled or NotificationEventTypes.ScheduleRestored
                or NotificationEventTypes.ScheduleDeleted
                or NotificationEventTypes.AssignmentPublished or NotificationEventTypes.AssignmentDueSoon
                or NotificationEventTypes.SessionMaterialAdded
                or NotificationEventTypes.AssignmentGraded or NotificationEventTypes.AttendanceAbsenceWarning
                or NotificationEventTypes.LearningPathPublished or NotificationEventTypes.ClassCompleted
                => Intersect(snapshot, activeStudentUserIds),
            NotificationEventTypes.SubmissionSubmitted or NotificationEventTypes.AssignmentDeadlinePassed
                or NotificationEventTypes.AttendanceAbsenceExceeded
                or NotificationEventTypes.LearningPathNeedsSupport or NotificationEventTypes.LearningPathCompleted
                => Intersect(snapshot, teacherUserId is null ? [] : [teacherUserId.Value]),
            NotificationEventTypes.ChatMentioned
                => snapshot.ToList(),
            NotificationEventTypes.SessionCommentCreated or NotificationEventTypes.ClassCancelled
                or NotificationEventTypes.ClassReopened
                => Intersect(
                    snapshot,
                    teacherUserId is null ? activeStudentUserIds : activeStudentUserIds.Append(teacherUserId.Value)),
            _ => []
        };
    }

    public static bool ShouldEnqueue(string eventType, IReadOnlyList<Guid> recipients)
        => recipients.Count > 0 && eventType is not "";

    private static List<Guid> Intersect(HashSet<Guid> snapshot, IEnumerable<Guid> eligible)
        => eligible.Where(snapshot.Contains).Distinct().ToList();
}
