using System.Text.Json;
using TuteClass.Application.Services.Assignments;
using TuteClass.Application.Services.Assignments.Helpers;
using TuteClass.Application.Services.Assignments.Models.AiContracts;

namespace TuteClass.Infrastructure.Messaging;

public sealed class ExamImportEventMessageProcessor(IAssignmentService eventService, IStemVisualService? stemVisualService = null)
    : IExamImportEventMessageProcessor
{
    public async Task ProcessAsync(
        string routingKey,
        ReadOnlyMemory<byte> body,
        CancellationToken cancellationToken = default)
    {
        if (body.IsEmpty) throw new JsonException("RabbitMQ event body is empty.");

        switch (routingKey)
        {
            case "ai.visual.generate.progress":
            case "ai.visual.generate.completed":
            case "ai.visual.generate.decided":
            case "ai.visual.generate.failed":
                if (stemVisualService is null) throw new ExamImportEventContractException("Visual consumer unavailable.");
                await stemVisualService.ProcessEventAsync(routingKey, body, cancellationToken);
                break;
            case ExamImportAiContract.ProgressRoutingKey:
                await eventService.HandleProgressEventAsync(
                    DeserializeRequired<ExamImportProgressEvent>(body),
                    cancellationToken);
                break;

            case ExamImportAiContract.CompletedRoutingKey:
                await eventService.HandleCompletedEventAsync(
                    DeserializeRequired<ExamImportCompletedEvent>(body),
                    cancellationToken);
                break;

            case ExamImportAiContract.FailedRoutingKey:
                await eventService.HandleFailedEventAsync(
                    DeserializeRequired<ExamImportFailedEvent>(body),
                    cancellationToken);
                break;

            case QuestionEditAiContract.CompletedRoutingKey:
                await eventService.HandleQuestionEditCompletedEventAsync(
                    DeserializeRequired<QuestionEditCompletedEvent>(body),
                    cancellationToken);
                break;

            case QuestionEditAiContract.FailedRoutingKey:
                await eventService.HandleQuestionEditFailedEventAsync(
                    DeserializeRequired<QuestionEditFailedEvent>(body),
                    cancellationToken);
                break;

            case AssignmentGenerateAiContract.ProgressRoutingKey:
                await eventService.HandleAssignmentGenerateProgressEventAsync(
                    DeserializeRequired<AssignmentGenerateProgressEvent>(body),
                    cancellationToken);
                break;

            case AssignmentGenerateAiContract.CompletedRoutingKey:
                await eventService.HandleAssignmentGenerateCompletedEventAsync(
                    DeserializeRequired<AssignmentGenerateCompletedEvent>(body),
                    cancellationToken);
                break;

            case AssignmentGenerateAiContract.FailedRoutingKey:
                await eventService.HandleAssignmentGenerateFailedEventAsync(
                    DeserializeRequired<AssignmentGenerateFailedEvent>(body),
                    cancellationToken);
                break;

            default:
                throw new ExamImportEventContractException("RabbitMQ routing key is not part of the exam import v1 contract.");
        }
    }

    private static T DeserializeRequired<T>(ReadOnlyMemory<byte> body)
        where T : class
        => JsonSerializer.Deserialize<T>(body.Span, ExamImportAiContract.JsonOptions)
           ?? throw new JsonException($"RabbitMQ payload could not be deserialized as {typeof(T).Name}.");
}
