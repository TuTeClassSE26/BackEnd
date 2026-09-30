using TuteClass.Application.Services.Assignments.Models.AiContracts;

namespace TuteClass.Infrastructure.Messaging;

public sealed class RabbitMqOptions
{
    public const string SectionName = "RabbitMQ";

    public string? Url { get; set; }
    public string HostName { get; set; } = "localhost";
    public int Port { get; set; } = 5672;
    public string UserName { get; set; } = "guest";
    public string Password { get; set; } = "guest";
    public string VirtualHost { get; set; } = "/";

    public string CommandExchangeName { get; set; } = "tuteclass.ai.commands";
    public string EventExchangeName { get; set; } = "tuteclass.ai.events";
    public string RetryExchangeName { get; set; } = "tuteclass.ai.retry";
    public string DeadLetterExchangeName { get; set; } = "tuteclass.ai.dead-letter";

    public string CommandRoutingKey { get; set; } = ExamImportAiContract.RequestedRoutingKey;
    public string EventRoutingKey { get; set; } = ExamImportAiContract.EventBindingPattern;
    public string EventQueueName { get; set; } = "backend.exam-import.events.v1";
    public string EventRetryQueueName { get; set; } = "backend.exam-import.events.retry.v1";
    public string EventDeadLetterQueueName { get; set; } = "backend.exam-import.dead-letter.v1";

    public string EssayGradingCommandRoutingKey { get; set; } = EssayGradingAiContract.RequestedRoutingKey;
    public string EssayGradingEventRoutingKey { get; set; } = EssayGradingAiContract.EventBindingPattern;
    public string EssayGradingEventQueueName { get; set; } = "backend.essay-grading.events.v1";
    public string EssayGradingEventRetryQueueName { get; set; } = "backend.essay-grading.events.retry.v1";
    public string EssayGradingEventDeadLetterQueueName { get; set; } = "backend.essay-grading.dead-letter.v1";

    public int OutboxMaxRetryCount { get; set; } = 10;
    public int OutboxRetryDelaySeconds { get; set; } = 5;
    public int OutboxPollIntervalMilliseconds { get; set; } = 2000;
    public int OutboxBatchSize { get; set; } = 20;
    public int OutboxClaimLeaseSeconds { get; set; } = 300;
    public int PublisherConfirmTimeoutSeconds { get; set; } = 10;

    public int ConsumerMaxRetryCount { get; set; } = 3;
    public int ConsumerRetryDelayMilliseconds { get; set; } = 30_000;
    public ushort ConsumerPrefetchCount { get; set; } = 10;
    public int ConsumerReconnectDelaySeconds { get; set; } = 5;

    public bool Enabled { get; set; }
}
