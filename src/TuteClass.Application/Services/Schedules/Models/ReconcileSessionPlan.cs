using TuteClass.Domain.Entities.Schedules;

namespace TuteClass.Application.Services.Schedules.Models;

public sealed record ReconcileSessionUpdate(
    ClassSession Session,
    ScheduleOccurrence Occurrence);

public sealed record ReconcileSessionPlan(
    IReadOnlyList<ClassSession> Keep,
    IReadOnlyList<ReconcileSessionUpdate> Update,
    IReadOnlyList<ClassSession> Cancel,
    IReadOnlyList<ScheduleOccurrence> Create);

