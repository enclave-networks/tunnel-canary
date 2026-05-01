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
    private readonly ILogger<CheckOrchestrator> _logger;

    public CheckOrchestrator(
        IContainerRunner runner,
        IHealthChecker checker,
        INotifier notifier,
        JsonStateStore store,
        Status status,
        ILogger<CheckOrchestrator> logger)
    {
        _runner = runner;
        _checker = checker;
        _notifier = notifier;
        _store = store;
        _status = status;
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

        var summary = result.Error ?? string.Join("; ", result.Findings.Select(f => f.Message));

        if (!result.Success)
        {
            if (!_status.AlertSuppressed)
            {
                _logger.LogWarning("Check failed — {Summary}", summary);
                _logger.LogWarning("Sending alert notification");

                try
                {
                    await _notifier.NotifyAsync(result, ct);
                    result.NotificationSent = true;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Failed to send notifications");
                }

                _status.AlertSuppressed = true;
            }
            else
            {
                _logger.LogWarning("Check failed — notification suppressed until recovery. Error: {Error}", summary);
            }
        }
        else
        {
            if (_status.AlertSuppressed)
            {
                _logger.LogDebug("Check passed — {Count} peers up, sending recovery notification", result.ConnectedPeerCount);
                result.IsRecovery = true;

                try
                {
                    await _notifier.NotifyAsync(result, ct);
                    result.NotificationSent = true;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Failed to send recovery notification");
                }

                _status.AlertSuppressed = false;
            }
            else
            {
                _logger.LogDebug("Check passed — {Count} peers up", result.ConnectedPeerCount);
            }
        }

        _status.LastResult = result;

        return result;
    }
}
