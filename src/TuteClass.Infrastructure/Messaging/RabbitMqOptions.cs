namespace TuteClass.Infrastructure.Messaging;

public sealed class RabbitMqOptions
{
    public const string SectionName = "RabbitMQ";

    public string HostName { get; set; } = "localhost";

    public int Port { get; set; } = 5672;

    public string UserName { get; set; } = "guest";

    public string Password { get; set; } = "guest";

    public string VirtualHost { get; set; } = "/";

    public string ExchangeName { get; set; } = "exam.events";

    public string CommandRoutingKey { get; set; } = "exam.import.process";

    public string EventQueueName { get; set; } = "exam.import.events.queue";

    public string EventRoutingKey { get; set; } = "exam.import.event.#";

    public int MaxRetryCount { get; set; } = 3;

    public int RetryDelaySeconds { get; set; } = 5;

    public int PublisherConfirmTimeoutSeconds { get; set; } = 10;

    public bool Enabled { get; set; } = true;
}
