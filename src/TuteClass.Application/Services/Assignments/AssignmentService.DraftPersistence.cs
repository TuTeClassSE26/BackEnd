using System.Text.Json;
using Microsoft.Extensions.Logging;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Services.Assignments.Models.AiContracts;
using TuteClass.Domain.Entities.Assignments;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.Assignments;

public sealed partial class AssignmentService
{
    private static void ValidateLinkedDraft(Assignment assignment, Guid teacherId)
    {
        if (assignment.CreatedByTeacherId != teacherId)
            throw new ForbiddenException("Bạn không có quyền chỉnh sửa bản nháp này.");
        if (assignment.IsDeleted || assignment.Status != AssignmentStatuses.Draft)
            throw new ConflictException("Assignment liên kết không phải bản nháp hợp lệ.", "DRAFT_LINK_INVALID");
    }

    // Preserve the current publish ingestion policy; official-confirmation policy is a separate decision.
    private async Task IngestOfficialRubricsOrThrowAsync(
        Assignment assignment, string? subject, string? gradeId, CancellationToken cancellationToken)
    {
        foreach (var question in assignment.Questions.Where(q => !q.IsDeleted && !string.IsNullOrWhiteSpace(q.Rubric)))
        {
            object rubric;
            try
            {
                using var document = JsonDocument.Parse(question.Rubric!);
                rubric = document.RootElement.Clone();
            }
            catch (JsonException)
            {
                throw new BadRequestException("Rubric không phải JSON hợp lệ.", "INVALID_RUBRIC");
            }

            var request = new IngestOfficialRubricAiRequest(
                QuestionId: question.QuestionId.ToString(),
                RawProblem: question.Content,
                IsOfficial: true,
                Subject: subject,
                Grade: int.TryParse(gradeId?.Replace("grade_", ""), out var grade) ? grade : null,
                Rubric: rubric);

            var succeeded = false;
            for (var attempt = 1; attempt <= 5; attempt++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    succeeded = await essayGradingAiClient.IngestOfficialRubricAsync(request, cancellationToken);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
                catch (Exception ex)
                {
                    logger.LogWarning(ex, "Rubric ingestion failed: QuestionId={QuestionId}, Attempt={Attempt}", question.QuestionId, attempt);
                }
                if (succeeded) break;
                if (attempt < 5) await Task.Delay(TimeSpan.FromMilliseconds(100 * attempt), cancellationToken);
            }
            if (!succeeded)
            {
                unitOfWork.ClearTrackedChanges();
                throw new ServiceUnavailableException("Không thể đồng bộ rubric với AI. Bản nháp chưa được phát hành.");
            }
        }
    }
}
