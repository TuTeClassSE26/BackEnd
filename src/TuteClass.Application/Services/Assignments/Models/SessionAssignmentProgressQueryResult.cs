using TuteClass.Domain.Entities.Assignments;

namespace TuteClass.Application.Services.Assignments.Models;

/// <summary>
/// Published assignments for one session and the class-wide submission progress.
/// </summary>
public sealed record SessionAssignmentProgressQueryResult(
    IReadOnlyList<Assignment> Assignments,
    int TotalStudentCount,
    IReadOnlyDictionary<Guid, int> SubmittedCountByAssignmentId);
