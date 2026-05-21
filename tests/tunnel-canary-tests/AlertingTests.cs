using TunnelCanary.Models;
using TunnelCanary.Tests.Helpers;

namespace TunnelCanary.Tests;

public class AlertingTests
{
    // ── Core lifecycle ──

    [Fact]
    [Trait("Category", "Lifecycle")]
    public async Task AllPeersHealthy_NoNotification()
    {
        var h = new OrchestratorHarness();
        h.Enqueue(Peers.Status(
            Peers.DiscoveryService("DS01", "discover.enclave.io"),
            Peers.Connected("AAAA", "Build Server"),
            Peers.Connected("BBBB", "Web Server")));

        await h.RunCycleAsync();

        Assert.Empty(h.Notifier.Notifications);
    }

    [Fact]
    [Trait("Category", "Lifecycle")]
    public async Task PeerGoesDown_SendsAlert()
    {
        var h = new OrchestratorHarness();

        h.Enqueue(Peers.Status(
            Peers.DiscoveryService("DS01", "discover.enclave.io"),
            Peers.Connected("AAAA", "Build Server"),
            Peers.Connected("BBBB", "Web Server")));
        await h.RunCycleAsync();

        h.Enqueue(Peers.Status(
            Peers.DiscoveryService("DS01", "discover.enclave.io"),
            Peers.Connected("AAAA", "Build Server"),
            Peers.Disconnected("BBBB", "Web Server")));
        await h.RunCycleAsync();

        Assert.Single(h.Notifier.Notifications);
        var alert = h.Notifier.Notifications[0];
        Assert.False(alert.IsRecovery);
        Assert.Single(alert.Findings);
        Assert.Equal("BBBB", alert.Findings[0].PeerName);
    }

    [Fact]
    [Trait("Category", "Lifecycle")]
    public async Task PeerStaysDown_AlertSuppressed()
    {
        var h = new OrchestratorHarness();

        h.Enqueue(Peers.Status(
            Peers.DiscoveryService("DS01", "discover.enclave.io"),
            Peers.Connected("AAAA", "Build Server"),
            Peers.Disconnected("BBBB", "Web Server")));
        await h.RunCycleAsync();

        h.Enqueue(Peers.Status(
            Peers.DiscoveryService("DS01", "discover.enclave.io"),
            Peers.Connected("AAAA", "Build Server"),
            Peers.Disconnected("BBBB", "Web Server")));
        await h.RunCycleAsync();

        Assert.Single(h.Notifier.Notifications);
    }

    [Fact]
    [Trait("Category", "Lifecycle")]
    public async Task PeerRecovers_SendsRecovery()
    {
        var h = new OrchestratorHarness();

        h.Enqueue(Peers.Status(
            Peers.DiscoveryService("DS01", "discover.enclave.io"),
            Peers.Disconnected("AAAA", "Build Server")));
        await h.RunCycleAsync();

        h.Enqueue(Peers.Status(
            Peers.DiscoveryService("DS01", "discover.enclave.io"),
            Peers.Connected("AAAA", "Build Server")));
        await h.RunCycleAsync();

        Assert.Equal(2, h.Notifier.Notifications.Count);

        var alert = h.Notifier.Notifications[0];
        Assert.False(alert.IsRecovery);

        var recovery = h.Notifier.Notifications[1];
        Assert.True(recovery.IsRecovery);
        Assert.Contains("recovered", recovery.Findings[0].Message);
        Assert.Contains("Build Server", recovery.Findings[0].Message);
    }

    [Fact]
    [Trait("Category", "Lifecycle")]
    public async Task PeerFailsAgainAfterRecovery_SendsNewAlert()
    {
        var h = new OrchestratorHarness();

        h.Enqueue(Peers.Status(
            Peers.DiscoveryService("DS01", "discover.enclave.io"),
            Peers.Disconnected("AAAA", "Build Server")));
        await h.RunCycleAsync();

        h.Enqueue(Peers.Status(
            Peers.DiscoveryService("DS01", "discover.enclave.io"),
            Peers.Connected("AAAA", "Build Server")));
        await h.RunCycleAsync();

        h.Enqueue(Peers.Status(
            Peers.DiscoveryService("DS01", "discover.enclave.io"),
            Peers.Disconnected("AAAA", "Build Server")));
        await h.RunCycleAsync();

        Assert.Equal(3, h.Notifier.Notifications.Count);
        Assert.False(h.Notifier.Notifications[0].IsRecovery);
        Assert.True(h.Notifier.Notifications[1].IsRecovery);
        Assert.False(h.Notifier.Notifications[2].IsRecovery);
    }

    // ── Multi-peer independence ──

    [Fact]
    [Trait("Category", "MultiPeer")]
    public async Task TwoPeersDownSimultaneously_SingleAlertWithBothFindings()
    {
        var h = new OrchestratorHarness();

        h.Enqueue(Peers.Status(
            Peers.DiscoveryService("DS01", "discover.enclave.io"),
            Peers.Disconnected("AAAA", "Build Server"),
            Peers.Disconnected("BBBB", "Web Server")));
        await h.RunCycleAsync();

        Assert.Single(h.Notifier.Notifications);
        var alert = h.Notifier.Notifications[0];
        Assert.False(alert.IsRecovery);
        Assert.Equal(2, alert.Findings.Count);

        var peerNames = alert.Findings.Select(f => f.PeerName).OrderBy(n => n).ToList();
        Assert.Equal(["AAAA", "BBBB"], peerNames);
    }

    [Fact]
    [Trait("Category", "MultiPeer")]
    public async Task SecondPeerFails_OnlyNewFailureAlerted()
    {
        var h = new OrchestratorHarness();

        h.Enqueue(Peers.Status(
            Peers.DiscoveryService("DS01", "discover.enclave.io"),
            Peers.Disconnected("AAAA", "Build Server"),
            Peers.Connected("BBBB", "Web Server")));
        await h.RunCycleAsync();

        h.Enqueue(Peers.Status(
            Peers.DiscoveryService("DS01", "discover.enclave.io"),
            Peers.Disconnected("AAAA", "Build Server"),
            Peers.Disconnected("BBBB", "Web Server")));
        await h.RunCycleAsync();

        Assert.Equal(2, h.Notifier.Notifications.Count);
        Assert.False(h.Notifier.Notifications[0].IsRecovery);
        Assert.False(h.Notifier.Notifications[1].IsRecovery);

        Assert.Equal("AAAA", h.Notifier.Notifications[0].Findings[0].PeerName);
        Assert.Single(h.Notifier.Notifications[1].Findings);
        Assert.Equal("BBBB", h.Notifier.Notifications[1].Findings[0].PeerName);
    }

    [Fact]
    [Trait("Category", "MultiPeer")]
    public async Task OnePeerRecoversOtherStillDown_OnlyRecoveryForRecoveredPeer()
    {
        var h = new OrchestratorHarness();

        h.Enqueue(Peers.Status(
            Peers.DiscoveryService("DS01", "discover.enclave.io"),
            Peers.Disconnected("AAAA", "Build Server"),
            Peers.Disconnected("BBBB", "Web Server")));
        await h.RunCycleAsync();

        h.Enqueue(Peers.Status(
            Peers.DiscoveryService("DS01", "discover.enclave.io"),
            Peers.Connected("AAAA", "Build Server"),
            Peers.Disconnected("BBBB", "Web Server")));
        await h.RunCycleAsync();

        Assert.Equal(2, h.Notifier.Notifications.Count);

        var recovery = h.Notifier.Notifications[1];
        Assert.True(recovery.IsRecovery);
        Assert.Single(recovery.Findings);
        Assert.Contains("Build Server", recovery.Findings[0].Message);
        Assert.Contains("recovered", recovery.Findings[0].Message);

        Assert.Equal(ComponentHealth.Unhealthy, h.Status.Components["BBBB"].Health);
    }

    // ── Infrastructure errors ──

    [Fact]
    [Trait("Category", "Infrastructure")]
    public async Task RunnerError_SendsInfrastructureAlert()
    {
        var h = new OrchestratorHarness();
        h.Enqueue("Network container 'enclave-probe' failed to start");

        await h.RunCycleAsync();

        Assert.Single(h.Notifier.Notifications);
        var alert = h.Notifier.Notifications[0];
        Assert.False(alert.IsRecovery);
        Assert.All(alert.Findings, f => Assert.Null(f.PeerName));
    }

    [Fact]
    [Trait("Category", "Infrastructure")]
    public async Task RunnerErrorContinues_Suppressed()
    {
        var h = new OrchestratorHarness();
        h.Enqueue("Network container 'enclave-probe' failed to start");
        h.Enqueue("Network container 'enclave-probe' failed to start");

        await h.RunCycleAsync();
        await h.RunCycleAsync();

        Assert.Single(h.Notifier.Notifications);
    }

    [Fact]
    [Trait("Category", "Infrastructure")]
    public async Task RunnerRecovers_SendsInfrastructureRecovery()
    {
        var h = new OrchestratorHarness();
        h.Enqueue("Network container 'enclave-probe' failed to start");
        await h.RunCycleAsync();

        h.Enqueue(Peers.Status(
            Peers.DiscoveryService("DS01", "discover.enclave.io"),
            Peers.Connected("AAAA", "Build Server")));
        await h.RunCycleAsync();

        Assert.Equal(2, h.Notifier.Notifications.Count);

        var recovery = h.Notifier.Notifications[1];
        Assert.True(recovery.IsRecovery);
        Assert.Contains(recovery.Findings, f => f.Message == "Infrastructure recovered");
    }

    // ── Component lifecycle ──

    [Fact]
    [Trait("Category", "ComponentLifecycle")]
    public async Task NewPeerAppearsHealthy_NoNotification()
    {
        var h = new OrchestratorHarness();

        h.Enqueue(Peers.Status(
            Peers.DiscoveryService("DS01", "discover.enclave.io"),
            Peers.Connected("AAAA", "Build Server")));
        await h.RunCycleAsync();

        h.Enqueue(Peers.Status(
            Peers.DiscoveryService("DS01", "discover.enclave.io"),
            Peers.Connected("AAAA", "Build Server"),
            Peers.Connected("BBBB", "Web Server")));
        await h.RunCycleAsync();

        Assert.Empty(h.Notifier.Notifications);
    }

    [Fact]
    [Trait("Category", "ComponentLifecycle")]
    public async Task PeerDepartsWhileHealthy_NoNotification()
    {
        var h = new OrchestratorHarness();

        h.Enqueue(Peers.Status(
            Peers.DiscoveryService("DS01", "discover.enclave.io"),
            Peers.Connected("AAAA", "Build Server"),
            Peers.Connected("BBBB", "Web Server")));
        await h.RunCycleAsync();

        h.Enqueue(Peers.Status(
            Peers.DiscoveryService("DS01", "discover.enclave.io"),
            Peers.Connected("AAAA", "Build Server")));
        await h.RunCycleAsync();

        Assert.Empty(h.Notifier.Notifications);
        Assert.False(h.Status.Components.ContainsKey("BBBB"));
    }

    [Fact]
    [Trait("Category", "ComponentLifecycle")]
    public async Task NewPeerAppearsUnhealthy_SendsAlert()
    {
        var h = new OrchestratorHarness();

        h.Enqueue(Peers.Status(
            Peers.DiscoveryService("DS01", "discover.enclave.io"),
            Peers.Connected("AAAA", "Build Server")));
        await h.RunCycleAsync();

        h.Enqueue(Peers.Status(
            Peers.DiscoveryService("DS01", "discover.enclave.io"),
            Peers.Connected("AAAA", "Build Server"),
            Peers.Disconnected("BBBB", "Web Server")));
        await h.RunCycleAsync();

        Assert.Single(h.Notifier.Notifications);
        Assert.Equal("BBBB", h.Notifier.Notifications[0].Findings[0].PeerName);
    }

    [Fact]
    [Trait("Category", "ComponentLifecycle")]
    public async Task PeerDepartsWhileUnhealthy_SendsDepartureNotification()
    {
        var h = new OrchestratorHarness();

        h.Enqueue(Peers.Status(
            Peers.DiscoveryService("DS01", "discover.enclave.io"),
            Peers.Disconnected("AAAA", "Build Server")));
        await h.RunCycleAsync();

        h.Enqueue(Peers.Status(
            Peers.DiscoveryService("DS01", "discover.enclave.io")));
        await h.RunCycleAsync();

        Assert.Equal(2, h.Notifier.Notifications.Count);

        var departure = h.Notifier.Notifications[1];
        Assert.True(departure.IsRecovery);
        Assert.Contains("departed monitoring", departure.Findings[0].Message);
        Assert.Contains("Build Server", departure.Findings[0].Message);

        Assert.False(h.Status.Components.ContainsKey("AAAA"));
    }

    // ── Discovery Service ──

    [Fact]
    [Trait("Category", "DiscoveryService")]
    public async Task DiscoveryServiceDown_SendsCriticalAlert()
    {
        var h = new OrchestratorHarness();
        h.Enqueue(Peers.Status(
            Peers.DiscoveryService("DS01", "discover.enclave.io", connected: false),
            Peers.Connected("AAAA", "Build Server")));

        await h.RunCycleAsync();

        Assert.Single(h.Notifier.Notifications);
        var alert = h.Notifier.Notifications[0];
        Assert.False(alert.IsRecovery);
        Assert.Contains(alert.Findings, f => f.PeerName == "DS01" && f.Severity == CheckSeverity.Critical);
    }

    [Fact]
    [Trait("Category", "DiscoveryService")]
    public async Task DiscoveryServiceRecovers_RecoveryHasPrefix()
    {
        var h = new OrchestratorHarness();

        h.Enqueue(Peers.Status(
            Peers.DiscoveryService("DS01", "discover.enclave.io", connected: false),
            Peers.Connected("AAAA", "Build Server")));
        await h.RunCycleAsync();

        h.Enqueue(Peers.Status(
            Peers.DiscoveryService("DS01", "discover.enclave.io", connected: true),
            Peers.Connected("AAAA", "Build Server")));
        await h.RunCycleAsync();

        var recovery = h.Notifier.Notifications[1];
        Assert.True(recovery.IsRecovery);
        Assert.Contains(recovery.Findings, f => f.Message.StartsWith("Discovery Service"));
    }

    // ── Flap handling ──

    [Fact]
    [Trait("Category", "Flap")]
    public async Task FlapFinding_ReplacesGenericDownFinding()
    {
        var h = new OrchestratorHarness();

        // First cycle: everything up (establishes peer as healthy in the component registry)
        h.Enqueue(Peers.Status(
            Peers.DiscoveryService("DS01", "discover.enclave.io"),
            Peers.Connected("AAAA", "Build Server")));
        await h.RunCycleAsync();

        // Second cycle: peer is down at end of monitoring, but a flap was detected during monitoring.
        // The HealthChecker will produce a generic "is down" finding, and the flap finding
        // replaces it in the orchestrator's flap-processing block.
        var flapFindings = new List<CheckFinding>
        {
            new()
            {
                Severity = CheckSeverity.Warning,
                Message = "Build Server (AAAA) tunnel dropped during monitoring",
                PeerName = "AAAA",
                Timestamp = DateTime.UtcNow
            }
        };

        h.EnqueueWithFlaps(
            Peers.Status(
                Peers.DiscoveryService("DS01", "discover.enclave.io"),
                Peers.Disconnected("AAAA", "Build Server")),
            flapFindings);
        await h.RunCycleAsync();

        Assert.Single(h.Notifier.Notifications);
        var alert = h.Notifier.Notifications[0];
        Assert.Single(alert.Findings);
        Assert.Contains("dropped during monitoring", alert.Findings[0].Message);
    }

    [Fact]
    [Trait("Category", "Flap")]
    public async Task FlapWithRestore_NoAlert()
    {
        var h = new OrchestratorHarness();

        // First cycle: peer up (establishes healthy baseline)
        h.Enqueue(Peers.Status(
            Peers.DiscoveryService("DS01", "discover.enclave.io"),
            Peers.Connected("AAAA", "Build Server")));
        await h.RunCycleAsync();

        // Second cycle: peer is back up at end of monitoring, but it flapped during the window.
        // The flap "dropped" finding gets a matching "restored" Info finding, so the orchestrator
        // downgrades the Warning to Info — no alert should fire.
        var flapFindings = new List<CheckFinding>
        {
            new()
            {
                Severity = CheckSeverity.Warning,
                Message = "Build Server (AAAA) tunnel dropped during monitoring",
                PeerName = "AAAA",
                Timestamp = DateTime.UtcNow
            },
            new()
            {
                Severity = CheckSeverity.Info,
                Message = "Build Server (AAAA) tunnel restored during monitoring",
                PeerName = "AAAA",
                Timestamp = DateTime.UtcNow
            }
        };

        h.EnqueueWithFlaps(
            Peers.Status(
                Peers.DiscoveryService("DS01", "discover.enclave.io"),
                Peers.Connected("AAAA", "Build Server")),
            flapFindings);
        await h.RunCycleAsync();

        Assert.Empty(h.Notifier.Notifications);
    }
}
