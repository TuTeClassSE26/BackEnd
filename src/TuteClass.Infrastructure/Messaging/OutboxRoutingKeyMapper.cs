using TuteClass.Application.Services.Assignments.Models.AiContracts;

namespace TuteClass.Infrastructure.Messaging;

public static class OutboxRoutingKeyMapper
{
    public static string For(string eventType, string defaultRoutingKey)
        => eventType switch
        {
            QuestionEditAiContract.EventType => QuestionEditAiContract.RequestedRoutingKey,
            DocumentPreviewAiContract.EventType => DocumentPreviewAiContract.RequestedRoutingKey,
            _ => defaultRoutingKey
        };
}
