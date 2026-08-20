using TuteClass.Application.Services.Schedules.Models;
using TuteClass.Domain.Entities.Schedules;

namespace TuteClass.Application.Services.Schedules;

public interface IScheduleReconcileHelper
{
    ReconcileSessionPlan Reconcile(
        IReadOnlyList<ClassSession> existingSessions,
        IReadOnlyList<ScheduleOccurrence> occurrences,
        DateTime effectiveFrom);
}
