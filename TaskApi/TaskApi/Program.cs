using Microsoft.EntityFrameworkCore;
using RabbitMQ.Client;
using TaskApi.DataConfiguration;
using TaskApi.Endpoints;
using TaskApi.Services.Implementations;
using TaskApi.Services.Interfaces;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<TaskContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("DefaultConnection")));

builder.Services.AddSingleton<IConnection>(sp =>
{
    var factory = new ConnectionFactory
    {
        HostName = builder.Configuration["RabbitMQ:Host"] ?? "localhost",
        UserName = builder.Configuration["RabbitMQ:UserName"] ?? "guest",
        Password = builder.Configuration["RabbitMQ:Password"] ?? "guest",
        Port = int.Parse(builder.Configuration["RabbitMQ:Port"] ?? "5672")
    };
    return factory.CreateConnectionAsync().GetAwaiter().GetResult();
});
builder.Services.AddSingleton<IRabbitMqService, RabbitMqService>();

builder.Services.Configure<HostOptions>(options =>
{
    options.ShutdownTimeout = TimeSpan.FromSeconds(5);
});

builder.Services.AddLogging();

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<TaskContext>();
    await db.Database.MigrateAsync();
}

app.MapTaskEndpoints();

var lifetime = app.Services.GetRequiredService<IHostApplicationLifetime>();
var rabbitMq = app.Services.GetRequiredService<IRabbitMqService>();
lifetime.ApplicationStopping.Register(async () =>
{
    await rabbitMq.CloseAsync(lifetime.ApplicationStopping);
});

app.Run();