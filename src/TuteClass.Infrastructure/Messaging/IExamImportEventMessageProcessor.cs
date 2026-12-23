namespace TuteClass.Infrastructure.Messaging;

public interface IExamImportEventMessageProcessor
{
    Task ProcessAsync(
        string routingKey,
        ReadOnlyMemory<byte> body,
        CancellationToken cancellationToken = default);
}
