using Microsoft.Extensions.Logging;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Services.Assignments.Helpers;
using TuteClass.Application.Services.Assignments.Models;

namespace TuteClass.Application.Services.Assignments;

public sealed partial class AssignmentService
{
    private async Task AuthorizeAntiCheatReportAsync(Guid assignmentId, CancellationToken cancellationToken)
    {
        var teacher = await TeacherAuthorizationHelper.RequireTeacherAsync(currentUser, userRepository, logger, cancellationToken);
        var assignment = await assignmentRepository.GetAssignmentByIdAsync(assignmentId, asNoTracking: true, cancellationToken: cancellationToken)
            ?? throw new NotFoundException("Assignment not found.");
        if (assignment.Class.TeacherId != teacher.TeacherId)
        {
            logger.LogWarning("Unauthorized anti-cheat report access: Teacher {TeacherId}, Assignment {AssignmentId}", teacher.TeacherId, assignmentId);
            throw new ForbiddenException("You can only view reports for your own class.");
        }
        if (!assignment.IsExam) throw new BadRequestException("Anti-cheat reports require an exam.");
    }

    private static void ValidateReportPage(int page, int pageSize)
    {
        if (page < 1 || pageSize < 1 || pageSize > 100 || (long)(page - 1) * pageSize > int.MaxValue)
            throw new BadRequestException("Invalid pagination: page >= 1 and pageSize between 1 and 100.");
    }

    public async Task<AntiCheatPage<TeacherAntiCheatAttemptDto>> GetAntiCheatReportAsync(Guid assignmentId,
        int page = 1, int pageSize = 20, CancellationToken cancellationToken = default)
    {
        await AuthorizeAntiCheatReportAsync(assignmentId, cancellationToken);
        ValidateReportPage(page, pageSize);
        return await assignmentRepository.GetAntiCheatReportAsync(assignmentId, page, pageSize, cancellationToken);
    }

    public async Task<AntiCheatPage<TeacherViolationDto>> GetAttemptViolationsAsync(Guid assignmentId, Guid attemptId,
        int page = 1, int pageSize = 20, CancellationToken cancellationToken = default)
    {
        await AuthorizeAntiCheatReportAsync(assignmentId, cancellationToken);
        ValidateReportPage(page, pageSize);
        var attempt = await assignmentRepository.GetAttemptByIdAsync(attemptId, asNoTracking: true, cancellationToken: cancellationToken);
        if (attempt is null || attempt.AssignmentId != assignmentId) throw new NotFoundException("Attempt not found in this assignment.");
        return await assignmentRepository.GetAttemptViolationsAsync(assignmentId, attemptId, page, pageSize, cancellationToken);
    }
}
