using System.Text;
using TunnelCanary.Configuration;
using TunnelCanary.Models;

namespace TunnelCanary.Services.Notifier;

public class NtfyNotifier
{
    private const string DefaultServerUrl = "https://ntfy.sh";

    private readonly IHttpClientFactory _httpFactory;
    private readonly ILogger<NtfyNotifier> _logger;

    public NtfyNotifier(IHttpClientFactory httpFactory, ILogger<NtfyNotifier> logger)
    {
        _httpFactory = httpFactory;
        _logger = logger;
    }

    public async Task NotifyAsync(NotificationChannel channel, CheckResult result, CancellationToken ct)
    {
        var url = BuildUrl(channel);
        if (url == null)
        {
            return;
        }

        var title = result.IsRecovery ? "Tunnel Canary Recovered" : "Tunnel Canary Alert";
        var priority = result.IsRecovery ? "3" : result.Findings.Any(f => f.Severity == CheckSeverity.Critical) ? "5" : "4";
        var tags = result.IsRecovery ? "white_check_mark" : "warning";

        await PostAsync(url, title, FormatMessage(result), priority, tags, ct);
    }

    public async Task SendTestAsync(NotificationChannel channel, CancellationToken ct)
    {
        var url = BuildUrl(channel);
        if (url == null)
        {
            return;
        }

        await PostAsync(url, "Tunnel Canary", "Test notification", "3", "test_tube", ct);
    }

    private static string? BuildUrl(NotificationChannel channel)
    {
        if (string.IsNullOrWhiteSpace(channel.NtfyTopic))
        {
            return null;
        }

        return $"{DefaultServerUrl}/{channel.NtfyTopic}";
    }

    private async Task PostAsync(string url, string title, string message, string priority, string tags, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new StringContent(message, Encoding.UTF8, "text/plain")
        };

        request.Headers.Add("X-Title", title);
        request.Headers.Add("X-Priority", priority);
        request.Headers.Add("X-Tags", tags);

        using var http = _httpFactory.CreateClient();
        var response = await http.SendAsync(request, ct);

        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(ct);
            _logger.LogWarning("Ntfy notification failed: {Status} — {Body}", response.StatusCode, body);
        }
    }

    private static string FormatMessage(CheckResult result)
    {
        var sb = new StringBuilder();

        sb.AppendLine($"Time: {result.Timestamp:u}");
        sb.AppendLine($"Peers: {result.ConnectedPeerCount}/{result.TotalPeerCount} up");
        sb.AppendLine($"Discovery Service: {(result.DiscoveryServiceConnected ? "Up" : "Down")}");

        if (result.Error != null)
        {
            sb.AppendLine($"Error: {result.Error}");
        }

        foreach (var finding in result.Findings)
        {
            sb.AppendLine($"[{finding.Severity}] {finding.Message}");
        }

        return sb.ToString().TrimEnd();
    }
}
