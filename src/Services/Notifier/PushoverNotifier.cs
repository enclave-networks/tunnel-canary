using System.Text;
using System.Text.Json;
using TunnelCanary.Configuration;
using TunnelCanary.Models;

namespace TunnelCanary.Services.Notifier;

public class PushoverNotifier
{
    private const string PushoverApiUrl = "https://api.pushover.net/1/messages.json";

    private readonly IHttpClientFactory _httpFactory;
    private readonly ILogger<PushoverNotifier> _logger;

    public PushoverNotifier(IHttpClientFactory httpFactory, ILogger<PushoverNotifier> logger)
    {
        _httpFactory = httpFactory;
        _logger = logger;
    }

    public async Task NotifyAsync(NotificationChannel channel, CheckResult result, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(channel.PushoverApiToken) || string.IsNullOrWhiteSpace(channel.PushoverUserKey))
        {
            return;
        }

        if (result.IsRecovery)
        {
            await PostAsync(channel, "Tunnel Canary Recovered", FormatMessage(result), 0, ct);
            return;
        }

        var hasCritical = result.Findings.Any(f => f.Severity == CheckSeverity.Critical);
        var title = hasCritical ? "Tunnel Canary Critical Alert" : "Tunnel Canary Warning";

        await PostAsync(channel, title, FormatMessage(result), hasCritical ? 2 : 1, ct);
    }

    public async Task SendTestAsync(NotificationChannel channel, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(channel.PushoverApiToken) || string.IsNullOrWhiteSpace(channel.PushoverUserKey))
        {
            return;
        }

        await PostAsync(channel, "Tunnel Canary", "Test notification", 0, ct);
    }

    private async Task PostAsync(NotificationChannel channel, string title, string message, int priority, CancellationToken ct)
    {
        var payload = priority >= 2
            ? JsonSerializer.Serialize(new
            {
                token = channel.PushoverApiToken,
                user = channel.PushoverUserKey,
                title,
                message,
                priority,
                retry = 300,
                expire = 3600
            })
            : JsonSerializer.Serialize(new
            {
                token = channel.PushoverApiToken,
                user = channel.PushoverUserKey,
                title,
                message,
                priority
            });

        var content = new StringContent(payload, Encoding.UTF8, "application/json");
        using var http = _httpFactory.CreateClient();
        var response = await http.PostAsync(PushoverApiUrl, content, ct);

        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(ct);
            _logger.LogWarning("Pushover notification failed: {Status} — {Body}", response.StatusCode, body);
        }
    }

    private static string FormatMessage(CheckResult result)
    {
        var sb = new StringBuilder();

        if (result.IsRecovery)
        {
            sb.AppendLine($"Peers: {result.ConnectedPeerCount}/{result.TotalPeerCount} up");
            return sb.ToString();
        }

        sb.AppendLine($"DS: {(result.DiscoveryServiceConnected ? "Up" : "Down")}");
        sb.AppendLine($"Peers: {result.ConnectedPeerCount}/{result.TotalPeerCount}");

        foreach (var finding in result.Findings)
        {
            sb.AppendLine($"[{finding.Severity}] {finding.Message}");
        }

        return sb.ToString();
    }
}
