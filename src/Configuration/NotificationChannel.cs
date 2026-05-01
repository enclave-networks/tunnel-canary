using System.Text.Json.Serialization;

namespace TunnelCanary.Configuration;

public class NotificationChannel
{
    public string Id { get; set; } = string.Empty;
    public NotificationChannelType Type { get; set; }
    public bool Enabled { get; set; } = true;

    // Slack
    public string? SlackWebhookUrl { get; set; }

    // Pushover
    public string? PushoverApiToken { get; set; }
    public string? PushoverUserKey { get; set; }

    // Ntfy
    public string? NtfyTopic { get; set; }

    public static string? Validate(NotificationChannel channel)
    {
        if (!Enum.IsDefined(channel.Type))
        {
            return "Invalid notification channel type";
        }

        if (channel.Type == NotificationChannelType.Slack)
        {
            if (string.IsNullOrWhiteSpace(channel.SlackWebhookUrl))
            {
                return "Slack webhook URL is required";
            }

            if (!channel.SlackWebhookUrl.StartsWith("https://hooks.slack.com/", StringComparison.OrdinalIgnoreCase))
            {
                return "Slack webhook URL must start with https://hooks.slack.com/";
            }
        }

        if (channel.Type == NotificationChannelType.Pushover)
        {
            if (string.IsNullOrWhiteSpace(channel.PushoverApiToken))
            {
                return "Pushover API token is required";
            }

            if (string.IsNullOrWhiteSpace(channel.PushoverUserKey))
            {
                return "Pushover user key is required";
            }
        }

        if (channel.Type == NotificationChannelType.Ntfy)
        {
            if (string.IsNullOrWhiteSpace(channel.NtfyTopic))
            {
                return "Ntfy topic is required";
            }
        }

        return null;
    }
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum NotificationChannelType
{
    Slack,
    Pushover,
    Ntfy
}
