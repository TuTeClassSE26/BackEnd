using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Exceptions;

namespace TuteClass.Infrastructure.Messaging;

public sealed class RabbitMqConnection : IRabbitMqConnection
{
    private readonly IConnectionFactory _connectionFactory;
    private readonly ILogger<RabbitMqConnection> _logger;
    private readonly object _syncRoot = new();
    private IConnection? _connection;
    private bool _disposed;

    public RabbitMqConnection(
        IOptions<RabbitMqOptions> options,
        ILogger<RabbitMqConnection> logger)
    {
        _logger = logger;
        var opt = options.Value;

        var connectionFactory = new ConnectionFactory
        {
            HostName = opt.HostName,
            Port = opt.Port,
            UserName = opt.UserName,
            Password = opt.Password,
            VirtualHost = opt.VirtualHost,
            DispatchConsumersAsync = true,
            AutomaticRecoveryEnabled = false
        };

        if (!string.IsNullOrWhiteSpace(opt.Url))
        {
            connectionFactory.Uri = new Uri(opt.Url, UriKind.Absolute);
        }

        _connectionFactory = connectionFactory;
    }

    public bool IsConnected => _connection is { IsOpen: true } && !_disposed;

    public bool TryConnect()
    {
        lock (_syncRoot)
        {
            if (IsConnected) return true;

            try
            {
                _logger.LogInformation("Attempting to connect to RabbitMQ broker...");
                _connection?.Dispose();
                _connection = null;
                _connection = _connectionFactory.CreateConnection();

                if (IsConnected)
                {
                    _logger.LogInformation("Successfully connected to RabbitMQ broker.");
                    return true;
                }

                return false;
            }
            catch (BrokerUnreachableException ex)
            {
                _logger.LogWarning(ex, "RabbitMQ broker unreachable.");
                return false;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unexpected error connecting to RabbitMQ broker.");
                return false;
            }
        }
    }

    public IModel CreateModel()
    {
        if (!IsConnected)
        {
            if (!TryConnect())
            {
                throw new InvalidOperationException("No RabbitMQ connection is available to perform this action.");
            }
        }

        return _connection!.CreateModel();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        try
        {
            _connection?.Dispose();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Error disposing RabbitMQ connection.");
        }
    }
}
