using Microsoft.Extensions.Logging;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Services.Assignments.Helpers;
using TuteClass.Application.Services.Assignments.Models;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.Assignments;

public sealed partial class AssignmentService
{
    public async Task<UnpublishExamResultDto> UnpublishExamAsync(
        Guid assignmentId,
        CancellationToken cancellationToken = default)
    {
        var teacher = await TeacherAuthorizationHelper.RequireTeacherAsync(
            currentUser, userRepository, logger, cancellationToken);

        var assignment = await assignmentRepository.GetAssignmentByIdAsync(
            assignmentId,
            includeQuestions: false,
            asNoTracking: false,
            cancellationToken)
            ?? throw new NotFoundException("Không tìm thấy bài tập.");

        await EnsureTeacherOwnsAssignmentClassAsync(teacher.TeacherId, assignment, cancellationToken);

        if (!string.Equals(assignment.Status, AssignmentStatuses.Published, StringComparison.Ordinal))
        {
            throw new BadRequestException(
                "Chỉ có thể kéo đề đã xuất bản về bản nháp.",
                "INVALID_ASSIGNMENT_STATUS");
        }

        if (assignment.SourceAssignmentId is not null)
        {
            throw new BadRequestException(
                "Bài này được giao lại từ kho nên không mở lại để sửa được. Hãy sửa bài gốc rồi giao lại.",
                "ASSIGNMENT_IS_COPY");
        }

        if (await assignmentRepository.HasAttemptsAsync(assignmentId, cancellationToken))
        {
            throw new ConflictException(
                "Đề đã có học sinh làm bài, không thể chỉnh sửa lại.",
                "ASSIGNMENT_HAS_ATTEMPTS");
        }

        var linkedJob = await examImportJobRepository.GetByAssignmentIdAsync(assignmentId, cancellationToken)
            ?? throw new NotFoundException("Không tìm thấy tiến trình nhập đề của bài tập này.");

        var job = await examImportJobRepository.GetByIdAsync(linkedJob.JobId, asNoTracking: false, cancellationToken)
            ?? throw new NotFoundException("Không tìm thấy tiến trình nhập đề của bài tập này.");

        if (job.TeacherId != teacher.TeacherId)
        {
            throw new ForbiddenException("Bạn không có quyền chỉnh sửa đề thi này.");
        }

        if (job.Status != ExamImportStatus.Published && job.Status != ExamImportStatus.ReviewRequired)
        {
            throw new BadRequestException(
                $"Không thể mở lại đề thi từ trạng thái '{job.Status}'.",
                "INVALID_STATE_TRANSITION");
        }

        assignment.Status = AssignmentStatuses.Draft;

        if (job.Status == ExamImportStatus.Published)
        {
            job.MarkAsReopenedForReview();
        }

        examImportJobRepository.Update(job);

        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (TransactionConflictException)
        {
            throw new ConflictException(
                "Đề thi vừa được thay đổi trạng thái. Vui lòng tải lại.",
                "UNPUBLISH_CONFLICT");
        }

        logger.LogInformation(
            "Unpublished assignment {AssignmentId} to Draft and reopened job {JobId} for review. TeacherId={TeacherId}",
            assignmentId,
            job.JobId,
            teacher.TeacherId);

        return new UnpublishExamResultDto(
            assignment.AssignmentId,
            job.JobId,
            assignment.ClassId,
            assignment.Status,
            job.Status.ToApiValue());
    }
}
