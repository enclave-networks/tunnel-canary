namespace TunnelCanary.Models;

public class CheckResult
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
    public bool Success => Findings.All(f => f.Severity < CheckSeverity.Warning);
    public List<CheckFinding> Findings { get; set; } = [];
    public string? RawStatusJson { get; set; }
    public string? Error { get; set; }
    public int ConnectedPeerCount { get; set; }
    public int TotalPeerCount { get; set; }
    public bool DiscoveryServiceConnected { get; set; }
    public bool IsRecovery { get; set; }
    public bool NotificationSent { get; set; }
}
