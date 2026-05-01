namespace TunnelCanary.Models;

public class CheckFinding
{
    public CheckSeverity Severity { get; set; }
    public string Message { get; set; } = string.Empty;
    public string? PeerName { get; set; }
    public DateTime? Timestamp { get; set; }
}

public enum CheckSeverity
{
    Info,
    Warning,
    Critical
}
