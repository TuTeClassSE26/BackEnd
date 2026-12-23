using System.Text.Json;
using TuteClass.Application.Services.Assignments.Models;
using TuteClass.Domain.Entities.Assignments;

namespace TuteClass.Application.Services.Assignments;

public interface IStemVisualService
{
    // Called inside the generation transaction, before persisting result JSON/outbox.
    Task<ExamImportParsedResult> PrepareGenerationAsync(ExamImportJob job, IReadOnlyList<JsonElement> raw,
        CancellationToken cancellationToken);
    Task ValidateGenerationReplayAsync(ExamImportJob job, IReadOnlyList<JsonElement> raw, CancellationToken cancellationToken);
    Task InvalidateEditAsync(Guid jobId, Guid questionId, JsonElement edit, CancellationToken cancellationToken);
    Task ValidateAndPinPublicationAsync(ExamImportJob job, Assignment assignment, CancellationToken cancellationToken);
    Task ProcessEventAsync(string routingKey, ReadOnlyMemory<byte> body, CancellationToken cancellationToken);
    Task<VisualReviewDto> GetReviewAsync(Guid jobId, Guid questionId, CancellationToken cancellationToken);
    Task ConfirmQuestionAsync(Guid jobId, Guid questionId, VisualConfirmQuestionInput input, CancellationToken cancellationToken);
    Task<Guid> ConfirmQuestionAndRegenerateAsync(Guid jobId, Guid questionId, VisualConfirmQuestionInput input, string idempotencyKey, CancellationToken cancellationToken);
    Task<IReadOnlyList<ExamImportReviewQuestionDto>> EnrichReviewAsync(Guid jobId, IReadOnlyList<ExamImportReviewQuestionDto> questions, CancellationToken cancellationToken);
    Task<Guid> RegenerateAsync(Guid jobId, Guid questionId, VisualRegenerateInput input, CancellationToken cancellationToken);
    Task ApproveAsync(Guid jobId, Guid questionId, VisualSelectionInput input, CancellationToken cancellationToken);
    Task RejectAsync(Guid jobId, Guid questionId, VisualSelectionInput input, CancellationToken cancellationToken);
    Task<VisualReservationDto> GetReservationAsync(Guid jobId, Guid questionId, Guid operationId, CancellationToken cancellationToken);
    Task ValidatePublishExpectationAsync(Guid jobId, Guid? expectedReviewVersion, IReadOnlyList<VisualPublishBinding>? bindings, CancellationToken cancellationToken);
    Task CancelAsync(Guid jobId, Guid questionId, VisualSelectionInput input, CancellationToken cancellationToken);
    Task RemoveOptionalAsync(Guid jobId, Guid questionId, VisualSelectionInput input, CancellationToken cancellationToken);
    // Caller must already have authorized the student/teacher against the published assignment.
    Task<PublishedVisualDto?> GetPublishedAsync(AssignmentQuestion question, CancellationToken cancellationToken);
    // The figure the current question version is drawn from, for an AI edit to redraw it; null for legacy questions.
    Task<QuestionFigureContext?> GetFigureContextAsync(Guid jobId, Guid questionId, CancellationToken cancellationToken);
}

/// <summary>Hidden construction, its role, and whether a generated image is currently shown.</summary>
public sealed record QuestionFigureContext(string? FigureSource, string? VisualRole, bool HasFigure);
