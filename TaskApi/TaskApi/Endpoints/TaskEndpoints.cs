using Microsoft.EntityFrameworkCore;
using TaskApi.DataConfiguration;
using TaskApi.Models;
using TaskApi.Services.Interfaces;

namespace TaskApi.Endpoints;

public static class TaskEndpoints
{
    public static void MapTaskEndpoints(this WebApplication app)
    {
        app.MapPost("/tasks", CreateTask);
        app.MapGet("/tasks", GetAllTasks);
        app.MapPut("/tasks/{id}/complete", CompleteTask);
        app.MapDelete("/tasks/{id}", DeleteTask);
    }

    private static async Task<IResult> CreateTask(TaskItem task, TaskContext db)
    {
        if (string.IsNullOrWhiteSpace(task.Title) || task.Title.Length > 200)
        {
            return Results.BadRequest(new { error = "Title must be between 1 and 200 characters" });
        }

        task.Id = Guid.NewGuid();
        task.IsCompleted = false;
        task.CreatedAt = DateTimeOffset.UtcNow;
        task.CompletedAt = null;

        await db.Tasks.AddAsync(task);
        await db.SaveChangesAsync();

        return Results.Created($"/tasks/{task.Id}", task);
    }

    private static async Task<IResult> GetAllTasks(TaskContext db)
    {
        var tasks = await db.Tasks.ToListAsync();
        return Results.Ok(tasks);
    }

    private static async Task<IResult> CompleteTask(Guid id, TaskContext db, IRabbitMqService rabbitMq)
    {
        var task = await db.Tasks.FindAsync(id);
        if (task == null)
        {
            return Results.NotFound();
        }

        if (task.IsCompleted)
        {
            return Results.Conflict(new { error = "Task already completed" });
        }

        task.IsCompleted = true;
        task.CompletedAt = DateTimeOffset.UtcNow;

        try
        {
            await db.SaveChangesAsync();

            _ = Task.Run(() => rabbitMq.PublishTaskCompletedAsync(task));

            return Results.Ok(task);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Results.Conflict(new { error = "Task was already completed by another request" });
        }
    }

    private static async Task<IResult> DeleteTask(Guid id, TaskContext db)
    {
        var task = await db.Tasks.FindAsync(id);
        if (task == null)
        {
            return Results.NotFound();
        }

        db.Tasks.Remove(task);
        await db.SaveChangesAsync();

        return Results.NoContent();
    }
}
