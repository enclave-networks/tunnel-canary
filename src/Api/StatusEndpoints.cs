using System.Net.ServerSentEvents;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using Docker.DotNet;
using Docker.DotNet.Models;
using TunnelCanary.Models;
using TunnelCanary.Services;
using TunnelCanary.Services.Runner;

namespace TunnelCanary.Api;

public static class StatusEndpoints
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() }
    };

    public static void MapStatusApi(this WebApplication app)
    {
        app.MapGet("/api/status", async (
            DockerClient docker,
            Status status,
            CancellationToken ct) =>
        {
            bool dockerReachable;
            string? containerState = null;

            try
            {
                var container = await docker.Containers.InspectContainerAsync(DockerContainerRunner.ContainerName, ct);
                dockerReachable = true;
                var raw = container.State.Status;
                containerState = string.IsNullOrEmpty(raw) ? raw : char.ToUpper(raw[0]) + raw[1..];
            }
            catch (DockerContainerNotFoundException)
            {
                dockerReachable = true;
                containerState = "Not found";
            }
            catch (Exception)
            {
                dockerReachable = false;
            }

            return Results.Ok(new
            {
                dockerReachable,
                containerName = DockerContainerRunner.ContainerName,
                containerState,
                lastCheckTime = status.LastResult?.Timestamp,
                lastCheckSuccess = status.LastResult?.Success
            });
        });

        app.MapGet("/api/status/stream", (Status status, StatusBroadcast broadcast, CancellationToken ct) =>
            TypedResults.ServerSentEvents(StreamStatusAsync(status, broadcast, ct)));
    }

    private static async IAsyncEnumerable<SseItem<string>> StreamStatusAsync(
        Status status,
        StatusBroadcast broadcast,
        [EnumeratorCancellation] CancellationToken ct)
    {
        var subscription = broadcast.Subscribe();

        try
        {
            yield return new SseItem<string>(SerializeSnapshot(status), "status");

            while (!ct.IsCancellationRequested)
            {
                await subscription.Reader.ReadAsync(ct);

                while (subscription.Reader.TryRead(out _)) { }

                yield return new SseItem<string>(SerializeSnapshot(status), "status");
            }
        }
        finally
        {
            broadcast.Unsubscribe(subscription);
        }
    }

    private static string SerializeSnapshot(Status status)
    {
        var snapshot = status.Current;

        return JsonSerializer.Serialize(new
        {
            stage = snapshot.Stage.ToString(),
            stageDetail = snapshot.Detail,
            stageChangedAt = snapshot.ChangedAt,
            checkCount = status.CheckCount,
            peers = status.Peers,
            recentLogs = status.RecentLogs
        }, JsonOptions);
    }
}
