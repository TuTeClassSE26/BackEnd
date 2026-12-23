using FluentValidation;
using TuteClass.Application.Common.Validation;
using TuteClass.Application.Services.Assignments.Validators;
using TuteClass.Application.Services.Assignments.Models;
using Microsoft.Extensions.Logging;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Domain.Entities.Assignments;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.Assignments;

public sealed partial class AssignmentService
{
    private static readonly TimeSpan IncidentWindow = TimeSpan.FromSeconds(2);

    public async Task<ViolationResultDto> ReportViolationAsync(Guid attemptId, ReportViolationInput input,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        await (reportViolationInputValidator ?? new ReportViolationValidator()).ValidateAndThrowAppAsync(input, cancellationToken);
        return await WithAttemptLockAsync(attemptId, () => ReportViolationCoreAsync(attemptId, input, cancellationToken), cancellationToken);
    }

    private async Task<ViolationResultDto> ReportViolationCoreAsync(Guid attemptId, ReportViolationInput input,
        CancellationToken cancellationToken)
    {
        var student = await RequireStudentAsync(cancellationToken);
        var attempt = await assignmentRepository.GetAttemptByIdAsync(attemptId, true, false, cancellationToken);
        if (attempt is null || attempt.IsDeleted) throw new NotFoundException("Attempt not found.");
        if (attempt.StudentId != student.StudentId)
        {
            logger.LogWarning("Unauthorized attempt access: Student {StudentId}, Attempt {AttemptId}", student.StudentId, attemptId);
            throw new ForbiddenException("This attempt belongs to another student.");
        }
        if (input.IdempotencyKey == Guid.Empty || input.IncidentId == Guid.Empty)
            throw new BadRequestException("IncidentId and Idempotency-Key must be non-empty UUIDs.", "INVALID_VIOLATION_ID");
        if (!ExamViolationTypes.IsValid(input.Type))
            throw new BadRequestException("Unsupported violation type.", "INVALID_VIOLATION_TYPE");
        // PostgreSQL timestamps have microsecond precision; normalize before replay comparison.
        DateTime? clientOccurredAt = input.ClientOccurredAt is { } clientTime
            ? new DateTime(clientTime.UtcTicks - clientTime.UtcTicks % 10, DateTimeKind.Utc) : null;

        logger.LogInformation("Violation received: Attempt {AttemptId}, Type {Type}, Incident {IncidentId}", attemptId, input.Type, input.IncidentId);
        // Ownership is always checked before replay. Replay precedes deadline/state handling:
        // a successful WARNING must remain the same response even after later submission.
        var receipt = await assignmentRepository.GetViolationReceiptAsync(attemptId, input.IdempotencyKey, cancellationToken);
        if (receipt is not null)
        {
            if (receipt.Type != input.Type || receipt.IncidentId != input.IncidentId ||
                receipt.ClientOccurredAt != clientOccurredAt)
                throw new ConflictException("Idempotency-Key was used with a different request.", "IDEMPOTENCY_KEY_REUSED");
            logger.LogInformation("Violation deduplicated by request key: Attempt {AttemptId}", attemptId);
            return new(receipt.ResultViolationCount, null, receipt.ResultAction, receipt.ResultSessionStatus, receipt.ResultSubmitReason,
                receipt.IsCounted, receipt.CountedViolationId);
        }

        var now = DateTime.UtcNow;
        if (attempt.Status == AttemptStatuses.InProgress &&
            (attempt.Assignment.IsDeleted || !attempt.Assignment.IsExam || attempt.Assignment.Status != AssignmentStatuses.Published))
            throw new BadRequestException("Invalid exam assignment.", "INVALID_EXAM");
        // Clipboard protection is enforced in the browser, not recorded as misconduct.
        // Keep accepting these legacy types so older clients cannot inflate the count.
        if (input.Type is ExamViolationTypes.CopyAttempt or ExamViolationTypes.PasteAttempt)
        {
            if (attempt.Status == AttemptStatuses.InProgress && now >= ResolveExpiresAt(attempt, attempt.Assignment))
            {
                FinalizeAttempt(attempt, AttemptSubmitReasons.TimeExpired, ResolveExpiresAt(attempt, attempt.Assignment));
                assignmentRepository.UpdateAttempt(attempt);
                await unitOfWork.SaveChangesAsync(cancellationToken);
            }
            return new(attempt.ViolationCount, null, "IGNORED", attempt.SessionStatus, attempt.SubmitReason);
        }
        var counted = false;
        var eventId = Guid.NewGuid();
        Guid? countedViolationId = null;
        if (attempt.Status == AttemptStatuses.InProgress)
        {
            var expiresAt = ResolveExpiresAt(attempt, attempt.Assignment);
            if (now >= expiresAt)
            {
                FinalizeAttempt(attempt, AttemptSubmitReasons.TimeExpired, expiresAt);
                assignmentRepository.UpdateAttempt(attempt);
            }
            else
            {
                // Only counted events anchor the window; raw duplicates never extend it.
                var duplicate = await assignmentRepository.GetRecentIncidentAsync(
                    attemptId, input.IncidentId, now - IncidentWindow, cancellationToken);
                if (duplicate is not null && CanGroup(duplicate.Type, input.Type))
                {
                    countedViolationId = duplicate.Id;
                    if (FocusPriority(input.Type) > FocusPriority(duplicate.RepresentativeType ?? duplicate.Type))
                        duplicate.RepresentativeType = input.Type;
                    logger.LogInformation("Violation deduplicated by incident: Attempt {AttemptId}, Incident {IncidentId}", attemptId, input.IncidentId);
                }
                else
                {
                    counted = true;
                    attempt.ViolationCount = checked(attempt.ViolationCount + 1);
                    countedViolationId = eventId;
                    attempt.LastViolationAt = now;

                    logger.LogInformation("Violation counted: Attempt {AttemptId}, Count {Count}", attemptId, attempt.ViolationCount);
                    assignmentRepository.UpdateAttempt(attempt);
                }
            }
        }
        else
            logger.LogInformation("Concurrent or late violation report: Attempt {AttemptId} already {Status}", attemptId, attempt.Status);

        var result = new ViolationResultDto(attempt.ViolationCount, null,
            attempt.SessionStatus == "ACTIVE" ? "WARNING" : attempt.SessionStatus,
            attempt.SessionStatus, attempt.SubmitReason, counted, countedViolationId);
        // Keep raw deduplicated/late reports as non-counted receipts. No client metadata accepted.
        await assignmentRepository.AddViolationAsync(new ExamViolation
        {
            Id = eventId, CountedViolationId = countedViolationId,
            RepresentativeType = counted ? input.Type : null,
            AttemptId = attemptId, Type = input.Type, IncidentId = input.IncidentId,
            IdempotencyKey = input.IdempotencyKey, OccurredAt = now,
            ClientOccurredAt = clientOccurredAt, IsCounted = counted,
            ResultViolationCount = result.ViolationCount, ResultAction = result.Action,
            ResultSessionStatus = result.SessionStatus, ResultSubmitReason = result.SubmitReason
        }, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return result;
    }

    private static int FocusPriority(string type) => type switch
    {
        ExamViolationTypes.TabSwitch => 3,
        ExamViolationTypes.FullscreenExit => 2,
        ExamViolationTypes.WindowBlur => 1,
        _ => 0
    };

    private static bool CanGroup(string first, string next) => first == next
        || (FocusPriority(first) > 0 && FocusPriority(next) > 0);
}
