using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.SignalR;
using Notification.Service.Hubs;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using TheoDoiBuuGui.Shared;

namespace Notification.Service.Services;

public sealed class RabbitMqConsumerService : BackgroundService
{
    private const int MaxRetries = 3;
    private readonly IConfiguration _configuration;
    private readonly IHubContext<TrackingNotificationHub> _hubContext;
    private readonly ILogger<RabbitMqConsumerService> _logger;
    private readonly ConcurrentDictionary<Guid, DateTimeOffset> _processedEvents = new();

    public RabbitMqConsumerService(
        IConfiguration configuration,
        IHubContext<TrackingNotificationHub> hubContext,
        ILogger<RabbitMqConsumerService> logger)
    {
        _configuration = configuration;
        _hubContext = hubContext;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var hostName = _configuration["RabbitMQ:HostName"] ?? "localhost";
        var port = int.TryParse(_configuration["RabbitMQ:Port"], out var p) ? p : 5672;
        var userName = _configuration["RabbitMQ:UserName"] ?? "guest";
        var password = _configuration["RabbitMQ:Password"] ?? "guest";
        var exchangeName = _configuration["RabbitMQ:ExchangeName"] ?? "shipment.events";
        var queueName = _configuration["RabbitMQ:QueueName"] ?? "notification.shipment.events";
        var dlxName = $"{exchangeName}.dlx";
        var dlqName = $"{queueName}.dlq";

        var factory = new ConnectionFactory
        {
            HostName = hostName,
            Port = port,
            UserName = userName,
            Password = password
        };

        while (!stoppingToken.IsCancellationRequested)
        {
            IConnection? connection = null;
            IChannel? channel = null;

            try
            {
                _logger.LogInformation(
                    "Connecting to RabbitMQ at {Host}:{Port}...",
                    hostName,
                    port);

                connection = await factory.CreateConnectionAsync(stoppingToken);
                channel = await connection.CreateChannelAsync(cancellationToken: stoppingToken);

                await channel.ExchangeDeclareAsync(
                    exchange: dlxName,
                    type: ExchangeType.Fanout,
                    durable: true,
                    autoDelete: false,
                    cancellationToken: stoppingToken);

                await channel.QueueDeclareAsync(
                    queue: dlqName,
                    durable: true,
                    exclusive: false,
                    autoDelete: false,
                    cancellationToken: stoppingToken);

                await channel.QueueBindAsync(
                    queue: dlqName,
                    exchange: dlxName,
                    routingKey: string.Empty,
                    cancellationToken: stoppingToken);

                await channel.ExchangeDeclareAsync(
                    exchange: exchangeName,
                    type: ExchangeType.Fanout,
                    durable: true,
                    autoDelete: false,
                    cancellationToken: stoppingToken);

                var queueArgs = new Dictionary<string, object?>
                {
                    ["x-dead-letter-exchange"] = dlxName
                };

                await channel.QueueDeclareAsync(
                    queue: queueName,
                    durable: true,
                    exclusive: false,
                    autoDelete: false,
                    arguments: queueArgs,
                    cancellationToken: stoppingToken);

                await channel.QueueBindAsync(
                    queue: queueName,
                    exchange: exchangeName,
                    routingKey: string.Empty,
                    cancellationToken: stoppingToken);

                var consumer = new AsyncEventingBasicConsumer(channel);
                consumer.ReceivedAsync += async (_, ea) =>
                {
                    try
                    {
                        var json = Encoding.UTF8.GetString(ea.Body.Span);
                        var evt = JsonSerializer.Deserialize<ShipmentStatusChangedEvent>(json);

                        if (evt is null)
                        {
                            _logger.LogWarning("Invalid event payload; routing to DLQ '{Dlq}'.", dlqName);
                            await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false, stoppingToken);
                            return;
                        }

                        if (!_processedEvents.TryAdd(evt.EventId, DateTimeOffset.UtcNow))
                        {
                            _logger.LogInformation(
                                "Duplicate event {EventId} for {TrackingCode} ignored (idempotent consumer).",
                                evt.EventId,
                                evt.TrackingCode);
                            await channel.BasicAckAsync(ea.DeliveryTag, multiple: false, stoppingToken);
                            return;
                        }

                        CleanupProcessedEventsIfNeeded();

                        _logger.LogInformation(
                            "Consumed event {EventId} (CorrelationId={CorrelationId}) for {TrackingCode}: {OldStatus} -> {NewStatus} at {Location}",
                            evt.EventId,
                            evt.CorrelationId ?? "N/A",
                            evt.TrackingCode,
                            evt.PreviousStatus,
                            evt.NewStatus,
                            evt.Location);

                        await _hubContext.Clients
                            .Group(evt.TrackingCode.ToUpperInvariant())
                            .SendAsync("ShipmentStatusChanged", evt, stoppingToken);

                        await _hubContext.Clients
                            .Group(TrackingNotificationHub.AllShipmentsGroup)
                            .SendAsync("ShipmentStatusChanged", evt, stoppingToken);

                        await channel.BasicAckAsync(ea.DeliveryTag, multiple: false, stoppingToken);
                    }
                    catch (Exception ex)
                    {
                        var retryCount = GetRetryCount(ea.BasicProperties);
                        if (retryCount < MaxRetries)
                        {
                            _logger.LogWarning(
                                ex,
                                "Error processing message {DeliveryTag}. Retrying ({Attempt}/{Max})...",
                                ea.DeliveryTag,
                                retryCount + 1,
                                MaxRetries);

                            var retryProps = new BasicProperties
                            {
                                Persistent = true,
                                ContentType = ea.BasicProperties.ContentType ?? "application/json",
                                MessageId = ea.BasicProperties.MessageId,
                                CorrelationId = ea.BasicProperties.CorrelationId,
                                Headers = new Dictionary<string, object?>
                                {
                                    ["x-retry-count"] = retryCount + 1
                                }
                            };

                            await channel.BasicPublishAsync(
                                exchange: string.Empty,
                                routingKey: queueName,
                                mandatory: false,
                                basicProperties: retryProps,
                                body: ea.Body,
                                cancellationToken: stoppingToken);

                            await channel.BasicAckAsync(ea.DeliveryTag, multiple: false, stoppingToken);
                        }
                        else
                        {
                            _logger.LogError(
                                ex,
                                "Message {DeliveryTag} exceeded max retries ({Max}). Routing to DLQ '{Dlq}'.",
                                ea.DeliveryTag,
                                MaxRetries,
                                dlqName);
                            await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false, stoppingToken);
                        }
                    }
                };

                await channel.BasicConsumeAsync(
                    queue: queueName,
                    autoAck: false,
                    consumer: consumer,
                    cancellationToken: stoppingToken);

                _logger.LogInformation(
                    "Listening on queue '{Queue}' (DLQ: '{Dlq}') bound to exchange '{Exchange}'.",
                    queueName,
                    dlqName,
                    exchangeName);

                var disconnectTcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                connection.ConnectionShutdownAsync += (_, args) =>
                {
                    _logger.LogWarning("RabbitMQ connection closed: {Reason}", args.ReplyText);
                    disconnectTcs.TrySetResult();
                    return Task.CompletedTask;
                };

                using var reg = stoppingToken.Register(() => disconnectTcs.TrySetResult());
                await disconnectTcs.Task;
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(
                    ex,
                    "RabbitMQ connection failed or interrupted. Retrying in 3 seconds...");
            }
            finally
            {
                if (channel is not null)
                {
                    await channel.DisposeAsync();
                }

                if (connection is not null)
                {
                    await connection.DisposeAsync();
                }
            }

            if (!stoppingToken.IsCancellationRequested)
            {
                await Task.Delay(TimeSpan.FromSeconds(3), stoppingToken);
            }
        }
    }

    private static int GetRetryCount(IReadOnlyBasicProperties? properties)
    {
        if (properties?.Headers is null || !properties.Headers.TryGetValue("x-retry-count", out var value))
        {
            return 0;
        }

        return value switch
        {
            int i => i,
            long l => (int)l,
            byte[] bytes when int.TryParse(Encoding.UTF8.GetString(bytes), out var parsed) => parsed,
            _ => 0
        };
    }

    private void CleanupProcessedEventsIfNeeded()
    {
        if (_processedEvents.Count <= 10_000) return;

        var cutoff = DateTimeOffset.UtcNow.AddHours(-1);
        foreach (var kvp in _processedEvents)
        {
            if (kvp.Value < cutoff)
            {
                _processedEvents.TryRemove(kvp.Key, out _);
            }
        }
    }
}
