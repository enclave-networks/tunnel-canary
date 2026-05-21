using TunnelCanary.Data;
using TunnelCanary.Models;
using TunnelCanary.Services.Checker;
using TunnelCanary.Services.Notifier;
using TunnelCanary.Services.Runner;

namespace TunnelCanary.Services.Orchestrator;

public class CheckOrchestrator
{
    private readonly IContainerRunner _runner;
    private readonly IHealthChecker _checker;
    private readonly INotifier _notifier;
    private readonly JsonStateStore _store;
    private readonly Status _status;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<CheckOrchestrator> _logger;

    public CheckOrchestrator(
        IContainerRunner runner,
        IHealthChecker checker,
        INotifier notifier,
        JsonStateStore store,
        Status status,
        TimeProvider timeProvider,
        ILogger<CheckOrchestrator> logger)
    {
        _runner = runner;
        _checker = checker;
        _notifier = notifier;
        _store = store;
        _status = status;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public async Task<CheckResult> ExecuteAsync(CancellationToken ct)
    {
        _status.SetStatus(CheckStage.Starting);

        var runResult = await _runner.RunCheckAsync(_store.State.ExcludedSystemIds, ct);

        _status.SetStatus(CheckStage.Evaluating);
        var result = _checker.Evaluate(runResult.Status, runResult.RawStatusJson, runResult.Error, _store.State.ExcludedSystemIds);

        // Flap findings ("tunnel dropped during monitoring") are strictly more informative than the
        // generic "is down" finding the health checker produces for the same peer. Replace the generic
        // finding with the flap finding so notifications aren't cluttered with redundant messages.
        var flapPeers = runResult.FlapFindings
            .Where(f => f.PeerName != null)
            .Select(f => f.PeerName!)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        result.Findings.RemoveAll(f => f.PeerName != null && flapPeers.Contains(f.PeerName));

        // A peer that dropped and restored within the monitoring window completed a full flap cycle —
        // the tunnel is back up, so there's nothing to alert on. Downgrade the "dropped" finding to
        // Info so it's still visible in the result but doesn't fail the check or trigger a notification.
        var restoredPeers = runResult.FlapFindings
            .Where(f => f.PeerName != null && f.Severity == CheckSeverity.Info)
            .Select(f => f.PeerName!)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var finding in runResult.FlapFindings)
        {
            if (finding.Severity == CheckSeverity.Warning && finding.PeerName != null && restoredPeers.Contains(finding.PeerName))
            {
                finding.Severity = CheckSeverity.Info;
            }
        }

        result.Findings.AddRange(runResult.FlapFindings);

        if (runResult.FlapFindings.Count > 0)
        {
            foreach (var flap in runResult.FlapFindings)
            {
                _logger.LogWarning("Flap detected — {Message}", flap.Message);
            }
        }

        // Infrastructure errors (container runner failures, no status data) prevent us from
        // seeing peer state, so handle them before peer reconciliation.
        var infrastructureFindings = result.Findings
            .Where(f => f.Severity >= CheckSeverity.Warning && f.PeerName == null)
            .ToList();

        if (infrastructureFindings.Count > 0)
        {
            if (!_status.InfrastructureAlerted)
            {
                _logger.LogWarning("Infrastructure failure: {Summary}",
                    string.Join("; ", infrastructureFindings.Select(f => f.Message)));

                _status.InfrastructureAlerted = true;
                await DispatchNotificationAsync(result, infrastructureFindings, isRecovery: false, ct);
            }
            else
            {
                _logger.LogWarning("Infrastructure failure — notification suppressed until recovery");
            }

            _status.LastResult = result;
            return result;
        }

        var recoveryFindings = new List<CheckFinding>();

        if (_status.InfrastructureAlerted)
        {
            _status.InfrastructureAlerted = false;

            recoveryFindings.Add(new CheckFinding
            {
                Severity = CheckSeverity.Info,
                Message = "Infrastructure recovered",
                Timestamp = _timeProvider.GetUtcNow().UtcDateTime
            });

            _logger.LogDebug("Infrastructure recovered");
        }

        var visiblePeers = _status.Peers.Where(p => !p.Excluded).ToList();

        var failingPeerIds = result.Findings
            .Where(f => f.Severity >= CheckSeverity.Warning && f.PeerName != null)
            .Select(f => f.PeerName!)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var visibleIds = visiblePeers
            .Select(p => p.SystemId)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var newFailureIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var continuingIds = new List<string>();

        foreach (var peer in visiblePeers)
        {
            var isUnhealthy = failingPeerIds.Contains(peer.SystemId);

            var label = string.IsNullOrWhiteSpace(peer.Name)
                ? peer.SystemId
                : $"{peer.Name} ({peer.SystemId})";

            if (!_status.Components.TryGetValue(peer.SystemId, out var component))
            {
                component = new MonitoredComponent
                {
                    SystemId = peer.SystemId,
                    Label = label,
                    Type = peer.Type,
                    Health = isUnhealthy ? ComponentHealth.Unhealthy : ComponentHealth.Healthy
                };

                _status.Components[peer.SystemId] = component;

                if (isUnhealthy)
                {
                    newFailureIds.Add(peer.SystemId);
                }
            }
            else
            {
                component.Label = label;
                component.Type = peer.Type;

                if (isUnhealthy && component.Health == ComponentHealth.Healthy)
                {
                    component.Health = ComponentHealth.Unhealthy;
                    newFailureIds.Add(peer.SystemId);
                }
                else if (!isUnhealthy && component.Health == ComponentHealth.Unhealthy)
                {
                    component.Health = ComponentHealth.Healthy;

                    recoveryFindings.Add(new CheckFinding
                    {
                        Severity = CheckSeverity.Info,
                        Message = $"{component.DisplayLabel} recovered",
                        PeerName = component.SystemId,
                        Timestamp = _timeProvider.GetUtcNow().UtcDateTime
                    });
                }
                else if (isUnhealthy)
                {
                    continuingIds.Add(peer.SystemId);
                }
            }
        }

        var departedIds = _status.Components.Keys
            .Where(id => !visibleIds.Contains(id))
            .ToList();

        foreach (var id in departedIds)
        {
            if (!_status.Components.TryGetValue(id, out var component))
            {
                continue;
            }

            if (component.Health == ComponentHealth.Unhealthy)
            {
                recoveryFindings.Add(new CheckFinding
                {
                    Severity = CheckSeverity.Info,
                    Message = $"{component.DisplayLabel} departed monitoring",
                    PeerName = component.SystemId,
                    Timestamp = _timeProvider.GetUtcNow().UtcDateTime
                });
            }

            _logger.LogInformation("Component departed monitoring: {Label}", component.Label);
            _status.Components.TryRemove(id, out _);
        }

        var newFailureFindings = result.Findings
            .Where(f => f.Severity >= CheckSeverity.Warning && f.PeerName != null)
            .Where(f => newFailureIds.Contains(f.PeerName!))
            .ToList();

        if (newFailureFindings.Count > 0)
        {
            var summary = string.Join("; ", newFailureFindings.Select(f => f.Message));
            _logger.LogWarning("Check failed — new failures: {Summary}", summary);
        }

        if (continuingIds.Count > 0)
        {
            _logger.LogWarning(
                "Check failed — notification suppressed for {Count} component(s) until recovery: {Components}",
                continuingIds.Count,
                string.Join(", ", continuingIds));
        }

        if (recoveryFindings.Count > 0)
        {
            _logger.LogDebug("Components recovered or departed: {Components}",
                string.Join(", ", recoveryFindings.Select(f => f.Message)));
        }

        if (failingPeerIds.Count == 0 && recoveryFindings.Count == 0)
        {
            _logger.LogDebug("Check passed — {Count} peers up", result.ConnectedPeerCount);
        }

        if (newFailureFindings.Count > 0)
        {
            _logger.LogWarning("Sending alert notification for {Count} component(s)", newFailureFindings.Count);
            await DispatchNotificationAsync(result, newFailureFindings, isRecovery: false, ct);
        }

        if (recoveryFindings.Count > 0)
        {
            _logger.LogDebug("Sending recovery notification for {Count} component(s)", recoveryFindings.Count);
            await DispatchNotificationAsync(result, recoveryFindings, isRecovery: true, ct);
        }

        _status.LastResult = result;

        return result;
    }

    private async Task DispatchNotificationAsync(
        CheckResult result,
        List<CheckFinding> findings,
        bool isRecovery,
        CancellationToken ct)
    {
        var notification = new CheckResult
        {
            Id = result.Id,
            Timestamp = result.Timestamp,
            Findings = findings,
            RawStatusJson = result.RawStatusJson,
            Error = result.Error,
            ConnectedPeerCount = result.ConnectedPeerCount,
            TotalPeerCount = result.TotalPeerCount,
            DiscoveryServiceConnected = result.DiscoveryServiceConnected,
            IsRecovery = isRecovery
        };

        try
        {
            await _notifier.NotifyAsync(notification, ct);
            result.NotificationSent = true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to send {Type} notification", isRecovery ? "recovery" : "alert");
        }
    }
}
