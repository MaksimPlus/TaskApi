using TaskApi.Models;

namespace TaskApi.Services.Interfaces;

public interface IRabbitMqService
{
    Task PublishTaskCompletedAsync(TaskItem task);
    Task CloseAsync(CancellationToken cancellationToken);
}
