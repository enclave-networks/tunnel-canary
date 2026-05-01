using TunnelCanary.Configuration;
using TunnelCanary.Data;
using TunnelCanary.Services.Notifier;

namespace TunnelCanary.Api;

public static class NotificationEndpoints
{
    public static void MapNotificationApi(this WebApplication app)
    {
        app.MapGet("/api/notifications", (JsonStateStore store) =>
            Results.Ok(store.State.NotificationChannels.Select(c => new
            {
                c.Id,
                type = c.Type.ToString(),
                c.Enabled,
                slackWebhookUrl = c.SlackWebhookUrl != null ? "****" : null,
                pushoverConfigured = !string.IsNullOrWhiteSpace(c.PushoverApiToken),
                ntfyTopic = c.NtfyTopic
            })));

        app.MapPost("/api/notifications", async (NotificationChannel channel, JsonStateStore store) =>
        {
            var error = NotificationChannel.Validate(channel);
            if (error != null) return Results.BadRequest(error);

            channel.Id = Guid.NewGuid().ToString("N");
            await store.MutateAsync(state => state.NotificationChannels.Add(channel));
            return Results.Created($"/api/notifications/{channel.Id}", new { channel.Id, type = channel.Type.ToString(), channel.Enabled });
        });

        app.MapPut("/api/notifications/{id}", async (string id, NotificationChannel channel, JsonStateStore store) =>
        {
            var error = NotificationChannel.Validate(channel);
            if (error != null) return Results.BadRequest(error);

            var found = false;
            channel.Id = id;
            await store.MutateAsync(state =>
            {
                var index = state.NotificationChannels.FindIndex(c => c.Id == id);
                if (index >= 0)
                {
                    state.NotificationChannels[index] = channel;
                    found = true;
                }
            });

            return found
                ? Results.Ok(new { channel.Id, type = channel.Type.ToString(), channel.Enabled })
                : Results.NotFound();
        });

        app.MapDelete("/api/notifications/{id}", async (string id, JsonStateStore store) =>
        {
            var removed = false;
            await store.MutateAsync(state => removed = state.NotificationChannels.RemoveAll(c => c.Id == id) > 0);
            return removed ? Results.NoContent() : Results.NotFound();
        });

        app.MapPost("/api/notifications/test", async (INotifier notifier, CancellationToken ct) =>
        {
            await notifier.SendTestAsync(ct);
            return Results.Ok(new { message = "Test notifications sent" });
        });
    }
}
