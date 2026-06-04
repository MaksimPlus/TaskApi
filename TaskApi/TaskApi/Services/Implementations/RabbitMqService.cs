using RabbitMQ.Client;
using System.Text;
using System.Text.Json;
using TaskApi.Models;
using TaskApi.Services.Interfaces;

namespace TaskApi.Services.Implementations;

public class RabbitMqService : IRabbitMqService, IAsyncDisposable
{
    private readonly IConnection _connection;
    private IChannel? _channel;
    private readonly ILogger<RabbitMqService> _logger;
    private readonly string _exchangeName = "task.events";
    private readonly string _routingKey = "task.completed";

    public RabbitMqService(IConnection connection, ILogger<RabbitMqService> logger)
    {
        _connection = connection;
        _logger = logger;
    }

    private async Task<IChannel> GetChannelAsync()
    {
        if (_channel == null || _channel.IsClosed)
        {
            _channel = await _connection.CreateChannelAsync();
            await _channel.ExchangeDeclareAsync(_exchangeName, ExchangeType.Topic, durable: true);
        }
        return _channel;
    }

    public async Task PublishTaskCompletedAsync(TaskItem task)
    {
        try
        {
            var channel = await GetChannelAsync();

            var message = new
            {
                taskId = task.Id,
                title = task.Title,
                completedAt = task.CompletedAt ?? DateTimeOffset.UtcNow,
                priority = task.Priority.ToString()
            };

            var body = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(message));
            var properties = new BasicProperties();

            await channel.BasicPublishAsync(
                exchange: _exchangeName,
                routingKey: _routingKey,
                mandatory: false,
                basicProperties: properties,
                body: body);

            _logger.LogInformation("Published task completed event for task {TaskId}", task.Id);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to publish task completed event for task {TaskId}", task.Id);
        }
    }

    public async Task CloseAsync(CancellationToken cancellationToken)
    {
        try
        {
            if (_channel != null && !_channel.IsClosed)
            {
                await _channel.CloseAsync(cancellationToken);
            }
            if (_connection.IsOpen)
            {
                await _connection.CloseAsync(cancellationToken);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error closing RabbitMQ connections");
        }
    }

    public async ValueTask DisposeAsync()
    {
        await CloseAsync(CancellationToken.None);
        _channel?.Dispose();
        _connection.Dispose();
    }
}
