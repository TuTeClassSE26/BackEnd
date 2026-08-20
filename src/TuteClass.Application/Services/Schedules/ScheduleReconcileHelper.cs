using TuteClass.Application.Services.Schedules.Models;
using TuteClass.Domain.Entities.Schedules;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.Schedules;

public sealed class ScheduleReconcileHelper : IScheduleReconcileHelper
{
    public ReconcileSessionPlan Reconcile(
        IReadOnlyList<ClassSession> existingSessions,
        IReadOnlyList<ScheduleOccurrence> occurrences,
        DateTime effectiveFrom)
    {
        var effectiveDate = effectiveFrom.Date;
        var occurrenceByDate = occurrences
            .Where(occurrence => occurrence.Date.Date >= effectiveDate)
            .GroupBy(occurrence => occurrence.Date.Date)
            .ToDictionary(group => group.Key, group => group.First());

        var keep = new List<ClassSession>();
        var update = new List<ReconcileSessionUpdate>();
        var cancel = new List<ClassSession>();
        var matchedDates = new HashSet<DateTime>();

        foreach (var session in existingSessions)
        {
            var sessionDate = session.StartDateTime.Date;
            if (sessionDate < effectiveDate || IsProtected(session))
            {
                keep.Add(session);
                if (occurrenceByDate.ContainsKey(sessionDate))
                {
                    matchedDates.Add(sessionDate);
                }

                continue;
            }

            if (IsScheduled(session) && occurrenceByDate.TryGetValue(sessionDate, out var occurrence))
            {
                update.Add(new ReconcileSessionUpdate(session, occurrence));
                matchedDates.Add(sessionDate);
                continue;
            }

            if (IsScheduled(session))
            {
                cancel.Add(session);
                continue;
            }

            keep.Add(session);
        }

        var create = occurrenceByDate
            .Where(pair => !matchedDates.Contains(pair.Key))
            .Select(pair => pair.Value)
            .OrderBy(occurrence => occurrence.StartDateTime)
            .ToList();

        return new ReconcileSessionPlan(keep, update, cancel, create);
    }

    public static bool IsProtected(ClassSession session)
    {
        if (string.Equals(session.Status, SessionStatus.Completed.ToString(), StringComparison.Ordinal) ||
            string.Equals(session.Status, SessionStatus.Cancelled.ToString(), StringComparison.Ordinal))
        {
            return true;
        }

        var lesson = session.Lesson;
        if (lesson is null)
        {
            return false;
        }

        if (!string.IsNullOrWhiteSpace(lesson.Title) ||
            !string.IsNullOrWhiteSpace(lesson.ContentSummary) ||
            !string.IsNullOrWhiteSpace(lesson.TeacherNote))
        {
            return true;
        }

        if (lesson.Attendances.Any(attendance => !attendance.IsDeleted) ||
            lesson.LearningMaterials.Any(material => !material.IsDeleted) ||
            lesson.Assignments.Any(assignment => !assignment.IsDeleted))
        {
            return true;
        }

        return false;
    }

    private static bool IsScheduled(ClassSession session)
        => string.Equals(session.Status, SessionStatus.Scheduled.ToString(), StringComparison.Ordinal);
}
