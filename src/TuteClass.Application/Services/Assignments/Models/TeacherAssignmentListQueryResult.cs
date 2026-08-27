using TuteClass.Domain.Entities.Assignments;

namespace TuteClass.Application.Services.Assignments.Models;

public sealed record TeacherAssignmentListQueryResult(
    IReadOnlyList<Assignment> Assignments,
    int TotalStudentCount,
    IReadOnlyDictionary<Guid, TeacherAssignmentAttemptStats> AttemptStatsByAssignmentId,
    IReadOnlyDictionary<Guid, Guid> ImportJobIdByAssignmentId);
