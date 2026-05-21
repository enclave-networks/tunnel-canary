using System.Reflection;
using Docker.DotNet;
using TunnelCanary.Api;
using TunnelCanary.Configuration;
using TunnelCanary.Data;
using TunnelCanary.Logging;
using TunnelCanary.Models;
using TunnelCanary.Services;
using TunnelCanary.Services.Checker;
using TunnelCanary.Services.Notifier;
using TunnelCanary.Services.Orchestrator;
using TunnelCanary.Services.Runner;
using TunnelCanary.Workers;

namespace TunnelCanary;

public class Program
{
    public static async Task Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);

        var store = new JsonStateStore("data/state.json");
        await store.LoadAsync();
        await EnvironmentSeeder.ApplyAsync(store);

        builder.Services.AddSingleton(store);

        var dockerSocket = OperatingSystem.IsWindows()
            ? "npipe://./pipe/docker_engine"
            : "unix:///var/run/docker.sock";

        var dockerConfig = new DockerClientConfiguration(new Uri(dockerSocket));
        builder.Services.AddSingleton(_ => dockerConfig);
        builder.Services.AddSingleton(_ => dockerConfig.CreateClient());

        builder.Services.AddSingleton<Status>();
        builder.Services.AddSingleton<StatusBroadcast>();
        builder.Services.AddSingleton<ILoggerProvider, DashboardLoggerProvider>();
        builder.Services.AddSingleton<IContainerRunner, DockerContainerRunner>();
        builder.Services.AddSingleton<IHealthChecker, HealthChecker>();

        builder.Services.AddHttpClient();
        builder.Services.AddSingleton<SlackNotifier>();
        builder.Services.AddSingleton<PushoverNotifier>();
        builder.Services.AddSingleton<NtfyNotifier>();
        builder.Services.AddSingleton<INotifier, CompositeNotifier>();

        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddScoped<CheckOrchestrator>();

        builder.Services.AddSingleton<CheckSchedulerService>();
        builder.Services.AddHostedService(sp => sp.GetRequiredService<CheckSchedulerService>());

        var app = builder.Build();

        app.UseStaticFiles();

        app.MapGet("/health", () => Results.Ok());
        var startedAt = DateTime.UtcNow;
        app.MapGet("/api/version", () => Results.Ok(new
        {
            version = typeof(Program).Assembly
                .GetCustomAttribute<System.Reflection.AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "unknown",
            startedAt
        }));

        app.MapCheckApi();
        app.MapCheckResultApi();
        app.MapNotificationApi();
        app.MapStatusApi();

        app.MapFallbackToFile("index.html");

        app.Run();
    }
}
