using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using System.Net;
using TaskApi.DataConfiguration;
using TaskApi.Models;
using TaskApi.Services.Interfaces;

namespace TaskApi.Tests;

public class CompleteTaskIntegrationTest
{
    private readonly HttpClient _client;
    private readonly Mock<IRabbitMqService> _rabbitMqMock;
    private readonly TestServer _server;
    private readonly TaskContext _dbContext;

    public CompleteTaskIntegrationTest()
    {
        _rabbitMqMock = new Mock<IRabbitMqService>();

        var builder = new WebHostBuilder()
            .ConfigureServices(services =>
            {
                services.AddRouting();
                services.AddLogging();

                services.AddDbContext<TaskContext>(options =>
                    options.UseInMemoryDatabase("TestDatabase"),
                    ServiceLifetime.Singleton);

                services.AddSingleton(_rabbitMqMock.Object);
            })
            .Configure(app =>
            {
                app.UseRouting();

                app.UseEndpoints(endpoints =>
                {
                    endpoints.MapPut("/tasks/{id}/complete", async context =>
                    {
                        var id = Guid.Parse((string)context.Request.RouteValues["id"]!);
                        var db = context.RequestServices.GetRequiredService<TaskContext>();
                        var rabbitMq = context.RequestServices.GetRequiredService<IRabbitMqService>();

                        var task = await db.Tasks.FindAsync(id);
                        if (task == null)
                        {
                            context.Response.StatusCode = 404;
                            return;
                        }

                        if (task.IsCompleted)
                        {
                            context.Response.StatusCode = 409;
                            await context.Response.WriteAsJsonAsync(new { error = "Task already completed" });
                            return;
                        }

                        task.IsCompleted = true;
                        task.CompletedAt = DateTimeOffset.UtcNow;

                        await db.SaveChangesAsync();
                        _ = Task.Run(() => rabbitMq.PublishTaskCompletedAsync(task));

                        await context.Response.WriteAsJsonAsync(task);
                    });
                });
            });

        _server = new TestServer(builder);
        _client = _server.CreateClient();

        _dbContext = _server.Services.GetRequiredService<TaskContext>();
        _dbContext.Database.EnsureCreated();
    }

    [Fact]
    public async Task CompleteNonExistentTask_ReturnsNotFound()
    {
        var response = await _client.PutAsync($"/tasks/{Guid.NewGuid()}/complete", null);
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task CompleteAlreadyCompletedTask_ReturnsConflict()
    {
        var task = new TaskItem
        {
            Id = Guid.NewGuid(),
            Title = "Test Task",
            Priority = Priority.Medium,
            IsCompleted = false,
            CreatedAt = DateTimeOffset.UtcNow,
            CompletedAt = null
        };

        _dbContext.Tasks.Add(task);
        await _dbContext.SaveChangesAsync();

        var checkTask = await _dbContext.Tasks.FindAsync(task.Id);
        Assert.NotNull(checkTask);

        var firstResponse = await _client.PutAsync($"/tasks/{task.Id}/complete", null);
        var firstContent = await firstResponse.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, firstResponse.StatusCode);

        var secondResponse = await _client.PutAsync($"/tasks/{task.Id}/complete", null);

        Assert.Equal(HttpStatusCode.Conflict, secondResponse.StatusCode);

        _rabbitMqMock.Verify(
            x => x.PublishTaskCompletedAsync(It.Is<TaskItem>(t => t.Id == task.Id)),
            Times.Once);
    }

    [Fact]
    public async Task CompleteTask_PublishesRabbitMqMessage()
    {
        var task = new TaskItem
        {
            Id = Guid.NewGuid(),
            Title = "Rabbit Test",
            Priority = Priority.High,
            IsCompleted = false,
            CreatedAt = DateTimeOffset.UtcNow
        };

        _dbContext.Tasks.Add(task);
        await _dbContext.SaveChangesAsync();

        var response = await _client.PutAsync($"/tasks/{task.Id}/complete", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        await Task.Delay(100);
        _rabbitMqMock.Verify(
            x => x.PublishTaskCompletedAsync(It.Is<TaskItem>(t => t.Id == task.Id && t.IsCompleted)),
            Times.Once);
    }
}