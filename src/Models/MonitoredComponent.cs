namespace TunnelCanary.Models;

public class MonitoredComponent
{
    public required string SystemId { get; init; }
    public string Label { get; set; } = string.Empty;
    public string Type { get; set; } = string.Empty;
    public ComponentHealth Health { get; set; } = ComponentHealth.Healthy;

    public string DisplayLabel => string.Equals(Type, "DiscoveryService", StringComparison.OrdinalIgnoreCase)
        ? $"Discovery Service {Label}"
        : Label;
}

public enum ComponentHealth
{
    Healthy,
    Unhealthy
}
