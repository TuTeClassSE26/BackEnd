using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Services.Assignments.Models;

namespace TuteClass.Application.Services.Assignments;

public sealed partial class AssignmentService
{
    public Task<StudentAttemptDto> GetAttemptQuestionsAsync(Guid attemptId, CancellationToken cancellationToken = default)
        => WithAttemptLockAsync(attemptId, () => GetAttemptQuestionsCoreAsync(attemptId, cancellationToken), cancellationToken);

    public Task<StudentAttemptResultDto> GetAttemptResultAsync(Guid attemptId, CancellationToken cancellationToken = default)
        => WithAttemptLockAsync(attemptId, () => GetAttemptResultCoreAsync(attemptId, cancellationToken), cancellationToken);

    public async Task<StudentAttemptStartDto> StartAttemptAsync(Guid examId, CancellationToken cancellationToken = default)
    {
        var student = await RequireStudentAsync(cancellationToken);
        return await InAttemptTransactionAsync(async () =>
        {
            await assignmentRepository.LockAttemptStartAsync(examId, student.StudentId, cancellationToken);
            return await StartAttemptCoreAsync(examId, cancellationToken);
        }, cancellationToken);
    }

    private async Task<T> WithAttemptLockAsync<T>(Guid attemptId, Func<Task<T>> operation, CancellationToken cancellationToken)
    {
        await RequireStudentAsync(cancellationToken);
        return await InAttemptTransactionAsync(async () =>
        {
            await assignmentRepository.LockAttemptAsync(attemptId, cancellationToken);
            return await operation();
        }, cancellationToken);
    }

    private async Task<T> InAttemptTransactionAsync<T>(Func<Task<T>> operation, CancellationToken cancellationToken)
    {
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        try
        {
            var result = await operation();
            await transaction.CommitAsync(cancellationToken);
            return result;
        }
        catch (BadRequestException exception) when (exception.Code is "ATTEMPT_EXPIRED" or "ATTEMPT_SUBMITTED")
        {
            // Autosave can finalize an expired attempt, then reject the attempted answer.
            // Preserve that timeout finalization while returning the existing API error.
            await transaction.CommitAsync(cancellationToken);
            throw;
        }
        catch (ConflictException exception) when (exception.Code == "ATTEMPT_ALREADY_COMPLETED")
        {
            // Start may finalize a stale attempt before rejecting a restart.
            await transaction.CommitAsync(cancellationToken);
            throw;
        }
        catch
        {
            await transaction.RollbackAsync(CancellationToken.None);
            unitOfWork.ClearTrackedChanges();
            throw;
        }
    }
}
