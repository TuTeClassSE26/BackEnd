using System.Text.Json;
using Microsoft.Extensions.Logging;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Services.Assignments.Models.AiContracts;
using TuteClass.Domain.Entities.Assignments;
using TuteClass.Domain.Entities.Messaging;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.Assignments;

public sealed partial class AssignmentService
{
    private async Task<Assignment?> FindReusableImportDraftAsync(
        Guid teacherId,
        IEnumerable<Guid> questionIds,
        CancellationToken cancellationToken)
        => await assignmentRepository.FindTeacherDraftOwningQuestionIdsAsync(
            teacherId,
            questionIds.Where(id => id != Guid.Empty).Distinct().ToArray(),
            cancellationToken);

    private async Task<IReadOnlySet<Guid>> LoadTakenQuestionIdsAsync(
        IEnumerable<Guid> questionIds,
        CancellationToken cancellationToken)
    {
        var ids = questionIds.Where(id => id != Guid.Empty).Distinct().ToArray();
        if (ids.Length == 0)
        {
            return new HashSet<Guid>();
        }

        return await assignmentRepository.GetTakenQuestionIdsAsync(ids, cancellationToken)
            ?? new HashSet<Guid>();
    }

    private static Guid AllocateQuestionId(Guid sourceId, IReadOnlySet<Guid> takenQuestionIds)
        => sourceId != Guid.Empty && !takenQuestionIds.Contains(sourceId) ? sourceId : Guid.NewGuid();

    private static void ValidateLinkedDraft(Assignment assignment, Guid teacherId)
    {
        if (assignment.CreatedByTeacherId != teacherId)
            throw new ForbiddenException("Bạn không có quyền chỉnh sửa bản nháp này.");
        if (assignment.IsDeleted || assignment.Status != AssignmentStatuses.Draft)
            throw new ConflictException("Assignment liên kết không phải bản nháp hợp lệ.", "DRAFT_LINK_INVALID");
    }

    // "grade_9", "Grade10", "10" -> school grade 1..12; "University"/"Other"/blank -> null.
    private static int? ParseSchoolGrade(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var match = System.Text.RegularExpressions.Regex.Match(value, @"\d+");
        return match.Success && int.TryParse(match.Value, out var grade) && grade is >= 1 and <= 12 ? grade : null;
    }

    /// <summary>
    /// Queue official-rubric ingest for background processing. Publish must not wait on AI HTTP.
    /// </summary>
    private async Task EnqueueOfficialRubricIngestAsync(
        Assignment assignment, string? subject, string? gradeId, CancellationToken cancellationToken)
    {
        // The subject name is not a topic; "Tổng hợp" lets the AI service infer the real chapter.
        const string topic = "Tổng hợp";
        // RAG retrieval filters on exact grade: never let the AI default an unknown grade to 10.
        int? grade = ParseSchoolGrade(gradeId) ?? ParseSchoolGrade(assignment.Class?.GradeLevel);

        // An AI rubric the teacher never confirmed is not official knowledge. Indexing it made
        // the AI reuse a wrong answer (A = 3√3 for √12 + √27 − √48) for every later rubric of
        // the same problem. It is indexed when the teacher confirms it (confirm-and-regrade).
        foreach (var question in assignment.Questions.Where(q =>
                     !q.IsDeleted
                     && !string.IsNullOrWhiteSpace(q.Rubric)
                     && !Helpers.AiDraftRubricReview.IsDraft(q.Rubric)))
        {
            JsonElement rubricElement;
            string officialSolution = string.Empty;
            try
            {
                using var document = JsonDocument.Parse(question.Rubric!);
                var root = document.RootElement;
                rubricElement = root.Clone();
                if (root.TryGetProperty("finalAnswer", out var finalAnswerEl)
                    && finalAnswerEl.ValueKind == JsonValueKind.String)
                {
                    officialSolution = finalAnswerEl.GetString() ?? string.Empty;
                }
                else if (root.TryGetProperty("final_answer", out var finalAnswerSnake)
                         && finalAnswerSnake.ValueKind == JsonValueKind.String)
                {
                    officialSolution = finalAnswerSnake.GetString() ?? string.Empty;
                }
            }
            catch (JsonException)
            {
                throw new BadRequestException("Rubric không phải JSON hợp lệ.", "INVALID_RUBRIC");
            }

            var messageId = Guid.NewGuid();
            var command = new OfficialRubricIngestCommand(
                SchemaVersion: OfficialRubricIngestAiContract.SchemaVersion,
                MessageId: messageId,
                AssignmentId: assignment.AssignmentId,
                QuestionId: question.QuestionId.ToString(),
                RawProblem: question.Content,
                IsOfficial: true,
                OfficialSolution: officialSolution,
                Subject: subject,
                Grade: grade,
                Topic: topic,
                Rubric: rubricElement,
                OwnerTeacherId: assignment.CreatedByTeacherId == Guid.Empty ? null : assignment.CreatedByTeacherId.ToString());

            await outboxRepository.AddAsync(new OutboxMessage
            {
                Id = messageId,
                EventType = OfficialRubricIngestAiContract.EventType,
                AggregateId = question.QuestionId.ToString(),
                Payload = OfficialRubricIngestAiContract.Serialize(command),
                Status = OutboxMessageStatus.Pending,
                CreatedAt = DateTime.UtcNow
            }, cancellationToken);

            logger.LogInformation(
                "Queued official rubric ingest: AssignmentId={AssignmentId}, QuestionId={QuestionId}, OutboxId={OutboxId}",
                assignment.AssignmentId,
                question.QuestionId,
                messageId);
        }
    }
}
