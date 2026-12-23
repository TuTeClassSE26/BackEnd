using RabbitMQ.Client;

namespace TuteClass.Infrastructure.Messaging;

public interface IRabbitMqConnection : IDisposable
{
    bool IsConnected { get; }

    bool TryConnect();

    IModel CreateModel();
}
