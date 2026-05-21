using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using TunnelCanary.Data;
using TunnelCanary.Models;
using TunnelCanary.Services;
using TunnelCanary.Services.Checker;
using TunnelCanary.Services.Orchestrator;
using TunnelCanary.Tests.Fakes;

namespace TunnelCanary.Tests.Helpers;

public class OrchestratorHarness
{
    public FakeNotifier Notifier { get; }
    public FakeContainerRunner Runner { get; }
    public Status Status { get; }
    public FakeTimeProvider TimeProvider { get; }

    private readonly CheckOrchestrator _orchestrator;

    public OrchestratorHarness(List<string>? excludedSystemIds = null)
    {
        var broadcast = new StatusBroadcast();
        Status = new Status(broadcast);
        TimeProvider = new FakeTimeProvider(new DateTimeOffset(2026, 5, 20, 12, 0, 0, System.TimeSpan.Zero));
        Notifier = new FakeNotifier();
        Runner = new FakeContainerRunner(Status, excludedSystemIds);

        var store = new JsonStateStore("nonexistent.json");
        var checker = new HealthChecker();

        _orchestrator = new CheckOrchestrator(
            Runner,
            checker,
            Notifier,
            store,
            Status,
            TimeProvider,
            NullLogger<CheckOrchestrator>.Instance);
    }

    public void Enqueue(EnclaveStatus status)
        => Runner.Enqueue(new Scenario(status));

    public void Enqueue(string error)
        => Runner.Enqueue(new Scenario(null, error));

    public void EnqueueWithFlaps(EnclaveStatus status, List<CheckFinding> flapFindings)
        => Runner.Enqueue(new Scenario(status, FlapFindings: flapFindings));

    public Task<CheckResult> RunCycleAsync()
        => _orchestrator.ExecuteAsync(CancellationToken.None);
}
