using TuteClass.Application.Services.Assignments.Models;

namespace TuteClass.Application.Services.Assignments;

public interface IAssignmentService
{
    Task<IReadOnlyList<TeacherAssignmentListItemDto>> GetTeacherAssignmentsByClassAsync(
        Guid classId,
        CancellationToken cancellationToken = default);
}
