using TunnelCanary.Models;

namespace TunnelCanary.Services.Checker;

public class HealthChecker : IHealthChecker
{
    public CheckResult Evaluate(EnclaveStatus? status, string? rawJson, string? runnerError, List<string> excludedSystemIds)
    {
        var result = new CheckResult
        {
            RawStatusJson = rawJson
        };

        if (runnerError != null)
        {
            result.Error = runnerError;
            result.Findings.Add(new CheckFinding
            {
                Severity = CheckSeverity.Critical,
                Message = runnerError
            });
            return result;
        }

        if (status?.Peers == null)
        {
            result.Findings.Add(new CheckFinding
            {
                Severity = CheckSeverity.Critical,
                Message = "Network container returned no status data — process may not be running inside the container"
            });
            return result;
        }

        var excluded = excludedSystemIds.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var monitoredPeers = status.Peers
            .Where(p => !excluded.Contains(p.Name))
            .Where(p => !p.IsAdministrativelyDown)
            .ToList();

        var dsPeers = monitoredPeers
            .Where(p => string.Equals(p.Type, "DiscoveryService", StringComparison.OrdinalIgnoreCase))
            .ToList();

        var regularPeers = monitoredPeers
            .Where(p => string.Equals(p.Type, "Regular", StringComparison.OrdinalIgnoreCase))
            .ToList();

        EvaluateDiscoveryService(dsPeers, result);
        EvaluatePeerConnections(regularPeers, result);
        EvaluateSubscriptionStates(monitoredPeers, result);

        return result;
    }

    private static void EvaluateDiscoveryService(List<StatusPeer> dsPeers, CheckResult result)
    {
        if (dsPeers.Count == 0)
        {
            result.DiscoveryServiceConnected = false;
            result.Findings.Add(new CheckFinding
            {
                Severity = CheckSeverity.Critical,
                Message = "Discovery Service peer not found in status"
            });
            return;
        }

        var allConnected = true;
        foreach (var ds in dsPeers)
        {
            if (ds.Tunnel == null)
            {
                allConnected = false;
                result.Findings.Add(new CheckFinding
                {
                    Severity = CheckSeverity.Critical,
                    Message = $"Discovery Service {ds.Label} is down",
                    PeerName = ds.Name
                });
            }
        }
        result.DiscoveryServiceConnected = allConnected;
    }

    private static void EvaluatePeerConnections(List<StatusPeer> regularPeers, CheckResult result)
    {
        result.TotalPeerCount = regularPeers.Count;
        result.ConnectedPeerCount = regularPeers.Count(p => p.Tunnel != null);

        foreach (var peer in regularPeers.Where(p => p.Tunnel == null))
        {
            result.Findings.Add(new CheckFinding
            {
                Severity = CheckSeverity.Warning,
                Message = $"{peer.Label} is down",
                PeerName = peer.Name
            });
        }

        foreach (var peer in regularPeers.Where(p => p.Tunnel != null && p.RoundTripTime == -1))
        {
            result.Findings.Add(new CheckFinding
            {
                Severity = CheckSeverity.Warning,
                Message = $"{peer.Label} has tunnel but RTT is -1 (error condition)",
                PeerName = peer.Name
            });
        }
    }

    private static void EvaluateSubscriptionStates(List<StatusPeer> peers, CheckResult result)
    {
        foreach (var peer in peers.Where(p => p.SubscriptionState is "Pending" or "Subscribing"))
        {
            result.Findings.Add(new CheckFinding
            {
                Severity = CheckSeverity.Warning,
                Message = $"{peer.Label} is stuck in {peer.SubscriptionState} state",
                PeerName = peer.Name
            });
        }
    }
}
