using TuteClass.Application.Services.Assignments.Models.AiContracts;

namespace TuteClass.Infrastructure.Messaging;

public static class OutboxRoutingKeyMapper
{
    public static string For(string eventType, string defaultRoutingKey, string? essayGradingRoutingKey = null)
        => eventType switch
        {
            StemVisualContract.EventType => StemVisualContract.RequestedRoutingKey,
            QuestionEditAiContract.EventType => QuestionEditAiContract.RequestedRoutingKey,
            DocumentPreviewAiContract.EventType => DocumentPreviewAiContract.RequestedRoutingKey,
            AssignmentGenerateAiContract.EventType => AssignmentGenerateAiContract.RequestedRoutingKey,
            "EssayGradingRequested" => essayGradingRoutingKey ?? "essay.grading.requested.v1",
            "RubricBatchGenerateRequested" => EssayGradingAiContract.RubricBatchRequestedRoutingKey,
            _ => defaultRoutingKey
        };
}

