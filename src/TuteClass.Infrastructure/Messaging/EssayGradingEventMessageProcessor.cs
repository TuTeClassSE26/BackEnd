using System.Text.Json;
using TuteClass.Application.Services.Assignments;
using TuteClass.Application.Services.Assignments.Models.AiContracts;

namespace TuteClass.Infrastructure.Messaging;

public sealed class EssayGradingEventMessageProcessor(IEssayGradingEventService eventService)
    : IEssayGradingEventMessageProcessor
{
    public async Task ProcessAsync(
        string routingKey,
        ReadOnlyMemory<byte> body,
        CancellationToken cancellationToken = default)
    {
        if (body.IsEmpty) throw new JsonException("RabbitMQ event body is empty.");

        switch (routingKey)
        {
            case EssayGradingAiContract.ProgressRoutingKey:
                await eventService.HandleProgressEventAsync(
                    DeserializeRequired<EssayGradingProgressEvent>(body),
                    cancellationToken);
                break;

            case EssayGradingAiContract.CompletedRoutingKey:
                await eventService.HandleCompletedEventAsync(
                    DeserializeRequired<EssayGradingCompletedEvent>(body),
                    cancellationToken);
                break;

            case EssayGradingAiContract.FailedRoutingKey:
                await eventService.HandleFailedEventAsync(
                    DeserializeRequired<EssayGradingFailedEvent>(body),
                    cancellationToken);
                break;

            case EssayGradingAiContract.RubricBatchCompletedRoutingKey:
                await eventService.HandleRubricBatchCompletedEventAsync(
                    DeserializeRequired<RubricBatchCompletedEvent>(body),
                    cancellationToken);
                break;

            case EssayGradingAiContract.RubricBatchFailedRoutingKey:
                await eventService.HandleRubricBatchFailedEventAsync(
                    DeserializeRequired<RubricBatchFailedEvent>(body),
                    cancellationToken);
                break;

            case EssayGradingAiContract.SubmissionGradingCompletedRoutingKey:
                await eventService.HandleSubmissionGradingCompletedEventAsync(
                    DeserializeRequired<SubmissionGradingCompletedEvent>(body),
                    cancellationToken);
                break;

            case EssayGradingAiContract.SubmissionGradingFailedRoutingKey:
                await eventService.HandleSubmissionGradingFailedEventAsync(
                    DeserializeRequired<SubmissionGradingFailedEvent>(body),
                    cancellationToken);
                break;

            default:
                throw new InvalidOperationException($"Routing key '{routingKey}' is not supported by essay grading event processor.");
        }
    }

    private static T DeserializeRequired<T>(ReadOnlyMemory<byte> body)
        where T : class
        => JsonSerializer.Deserialize<T>(body.Span, EssayGradingAiContract.JsonOptions)
           ?? throw new JsonException($"RabbitMQ payload could not be deserialized as {typeof(T).Name}.");
}
