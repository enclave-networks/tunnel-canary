using TunnelCanary.Data;

namespace TunnelCanary.Configuration;

public static class EnvironmentSeeder
{
    public static async Task ApplyAsync(JsonStateStore store)
    {
        var dirty = false;

        dirty |= SeedExclusions(store);
        dirty |= SeedSlack(store);
        dirty |= SeedPushover(store);
        dirty |= SeedNtfy(store);

        if (dirty)
        {
            await store.MutateAsync(_ => { });
        }
    }

    private static bool SeedExclusions(JsonStateStore store)
    {
        var raw = Environment.GetEnvironmentVariable("EXCLUDED_SYSTEM_IDS");
        if (string.IsNullOrWhiteSpace(raw)) return false;

        var ids = raw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(s => s.Length > 0)
            .ToList();

        store.State.ExcludedSystemIds = ids;
        return true;
    }

    private static bool SeedSlack(JsonStateStore store)
    {
        var url = Environment.GetEnvironmentVariable("SLACK_WEBHOOK_URL");
        if (string.IsNullOrWhiteSpace(url)) return false;

        return UpsertChannel(store, "env-slack", NotificationChannelType.Slack, ch =>
        {
            ch.SlackWebhookUrl = url;
        });
    }

    private static bool SeedPushover(JsonStateStore store)
    {
        var token = Environment.GetEnvironmentVariable("PUSHOVER_API_TOKEN");
        var userKey = Environment.GetEnvironmentVariable("PUSHOVER_USER_KEY");
        if (string.IsNullOrWhiteSpace(token) || string.IsNullOrWhiteSpace(userKey)) return false;

        return UpsertChannel(store, "env-pushover", NotificationChannelType.Pushover, ch =>
        {
            ch.PushoverApiToken = token;
            ch.PushoverUserKey = userKey;
        });
    }

    private static bool SeedNtfy(JsonStateStore store)
    {
        var topic = Environment.GetEnvironmentVariable("NTFY_TOPIC");
        if (string.IsNullOrWhiteSpace(topic)) return false;

        return UpsertChannel(store, "env-ntfy", NotificationChannelType.Ntfy, ch =>
        {
            ch.NtfyTopic = topic;
        });
    }

    private static bool UpsertChannel(JsonStateStore store, string id, NotificationChannelType type, Action<NotificationChannel> configure)
    {
        var existing = store.State.NotificationChannels.FirstOrDefault(c => c.Id == id);

        if (existing != null)
        {
            configure(existing);
            return true;
        }

        var channel = new NotificationChannel
        {
            Id = id,
            Type = type,
            Enabled = true
        };
        configure(channel);
        store.State.NotificationChannels.Add(channel);
        return true;
    }
}
