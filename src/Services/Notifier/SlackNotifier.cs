using System.Text;
using System.Text.Json;
using TunnelCanary.Configuration;
using TunnelCanary.Models;

namespace TunnelCanary.Services.Notifier;

public class SlackNotifier
{
    private readonly IHttpClientFactory _httpFactory;
    private readonly ILogger<SlackNotifier> _logger;

    public SlackNotifier(IHttpClientFactory httpFactory, ILogger<SlackNotifier> logger)
    {
        _httpFactory = httpFactory;
        _logger = logger;
    }

    public async Task NotifyAsync(NotificationChannel channel, CheckResult result, CancellationToken ct)
    {
        if (!IsValidWebhookUrl(channel.SlackWebhookUrl))
        {
            return;
        }

        var message = FormatMessage(result);
        await PostAsync(channel.SlackWebhookUrl!, message, ct);
    }

    public async Task SendTestAsync(NotificationChannel channel, CancellationToken ct)
    {
        if (!IsValidWebhookUrl(channel.SlackWebhookUrl))
        {
            return;
        }

        await PostAsync(channel.SlackWebhookUrl!, "Tunnel Canary test notification", ct);
    }

    private static bool IsValidWebhookUrl(string? url) =>
        !string.IsNullOrWhiteSpace(url) &&
        url.StartsWith("https://hooks.slack.com/", StringComparison.OrdinalIgnoreCase);

    private async Task PostAsync(string webhookUrl, string text, CancellationToken ct)
    {
        var payload = JsonSerializer.Serialize(new { text });
        var content = new StringContent(payload, Encoding.UTF8, "application/json");

        using var http = _httpFactory.CreateClient();
        var response = await http.PostAsync(webhookUrl, content, ct);

        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(ct);
            _logger.LogWarning("Slack notification failed: {Status} — {Body}", response.StatusCode, body);
        }
    }

    private static string FormatMessage(CheckResult result)
    {
        var sb = new StringBuilder();

        if (result.IsRecovery)
        {
            sb.AppendLine(":white_check_mark: *Tunnel Canary Recovered*");
            sb.AppendLine($"Time: {result.Timestamp:u}");
            sb.AppendLine($"Peers: {result.ConnectedPeerCount}/{result.TotalPeerCount} up");
            return sb.ToString();
        }

        sb.AppendLine(":warning: *Tunnel Canary Alert*");
        sb.AppendLine($"Time: {result.Timestamp:u}");
        sb.AppendLine($"Discovery Service: {(result.DiscoveryServiceConnected ? "Up" : "Down")}");
        sb.AppendLine($"Peers: {result.ConnectedPeerCount}/{result.TotalPeerCount} up");
        sb.AppendLine();

        foreach (var finding in result.Findings)
        {
            var icon = finding.Severity == CheckSeverity.Critical ? ":red_circle:" : ":large_yellow_circle:";
            sb.AppendLine($"{icon} [{finding.Severity}] {finding.Message}");
        }

        return sb.ToString();
    }
}
