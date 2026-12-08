using System.Text;
using System.Text.Json;
using RabbitMQ.Client;
using TheoDoiBuuGui.Shared;

namespace Tracking.Api.Services;

public sealed class RabbitMqPublisher : IAsyncDisposable
{
    private readonly IConfiguration _configuration;
    private readonly ILogger<RabbitMqPublisher> _logger;
    private readonly SemaphoreSlim _lock = new(1, 1);

    private IConnection? _connection;
    private IChannel? _channel;

    public RabbitMqPublisher(IConfiguration configuration, ILogger<RabbitMqPublisher> logger)
    {
        _configuration = configuration;
        _logger = logger;
    }

    private string ExchangeName => _configuration["RabbitMQ:ExchangeName"] ?? "shipment.events";

    private async Task<IChannel> EnsureChannelAsync(CancellationToken cancellationToken)
    {
        if (_connection is { IsOpen: true } && _channel is { IsOpen: true })
        {
            return _channel;
        }

        await _lock.WaitAsync(cancellationToken);
        try
        {
            if (_connection is { IsOpen: true } && _channel is { IsOpen: true })
            {
                return _channel;
            }

            if (_channel is not null)
            {
                await _channel.DisposeAsync();
                _channel = null;
            }

            if (_connection is not null)
            {
                await _connection.DisposeAsync();
                _connection = null;
            }

            var factory = new ConnectionFactory
            {
                HostName = _configuration["RabbitMQ:HostName"] ?? "localhost",
                Port = int.TryParse(_configuration["RabbitMQ:Port"], out var port) ? port : 5672,
                UserName = _configuration["RabbitMQ:UserName"] ?? "guest",
                Password = _configuration["RabbitMQ:Password"] ?? "guest"
            };

            _connection = await factory.CreateConnectionAsync(cancellationToken);
            _channel = await _connection.CreateChannelAsync(cancellationToken: cancellationToken);

            await _channel.ExchangeDeclareAsync(
                exchange: ExchangeName,
                type: ExchangeType.Fanout,
                durable: true,
                autoDelete: false,
                cancellationToken: cancellationToken);

            _logger.LogInformation(
                "Connected to RabbitMQ at {Host}:{Port}, exchange '{Exchange}' ready.",
                factory.HostName,
                factory.Port,
                ExchangeName);

            return _channel;
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task<bool> PublishStatusChangedAsync(
        ShipmentStatusChangedEvent @event,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var channel = await EnsureChannelAsync(cancellationToken);
            var json = JsonSerializer.Serialize(@event);
            var body = Encoding.UTF8.GetBytes(json);

            var properties = new BasicProperties
            {
                Persistent = true,
                ContentType = "application/json",
                MessageId = @event.EventId.ToString(),
                CorrelationId = @event.CorrelationId
            };

            await channel.BasicPublishAsync(
                exchange: ExchangeName,
                routingKey: string.Empty,
                mandatory: false,
                basicProperties: properties,
                body: body,
                cancellationToken: cancellationToken);

            _logger.LogInformation(
                "Published ShipmentStatusChangedEvent {EventId} for {TrackingCode}: {OldStatus} -> {NewStatus} at {Location}",
                @event.EventId,
                @event.TrackingCode,
                @event.PreviousStatus,
                @event.NewStatus,
                @event.Location);

            return true;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(
                ex,
                "Could not publish event {EventId} for {TrackingCode} to RabbitMQ. Shipment data is still saved in database.",
                @event.EventId,
                @event.TrackingCode);

            return false;
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_channel is not null)
        {
            await _channel.DisposeAsync();
        }

        if (_connection is not null)
        {
            await _connection.DisposeAsync();
        }

        _lock.Dispose();
    }
}
