using TunnelCanary.Models;
using TunnelCanary.Services.Runner;

namespace TunnelCanary.Tests.Fakes;

public record Scenario(EnclaveStatus? Status, string? Error = null, List<CheckFinding>? FlapFindings = null);

public class FakeContainerRunner : IContainerRunner
{
    private readonly Status _status;
    private readonly List<string> _excludedSystemIds;
    private readonly Queue<Scenario> _scenarios = new();

    public FakeContainerRunner(Status status, List<string>? excludedSystemIds = null)
    {
        _status = status;
        _excludedSystemIds = excludedSystemIds ?? [];
    }

    public void Enqueue(Scenario scenario) => _scenarios.Enqueue(scenario);

    public Task<RunResult> RunCheckAsync(List<string> excludedSystemIds, CancellationToken ct)
    {
        var scenario = _scenarios.Dequeue();

        if (scenario.Status?.Peers != null)
        {
            var excluded = _excludedSystemIds.ToHashSet(StringComparer.OrdinalIgnoreCase);

            _status.Peers = scenario.Status.Peers
                .Select(p => new Peer
                {
                    Name = p.Description ?? string.Empty,
                    SystemId = p.Name,
                    Type = p.Type ?? string.Empty,
                    Connected = p.Tunnel != null,
                    State = p.Tunnel != null ? "Connected" : "Disconnected",
                    Endpoint = p.Tunnel?.ProtocolEndPoint,
                    Relayed = p.Tunnel?.Type == TunnelType.Relayed,
                    RoundTripTime = p.RoundTripTime,
                    Excluded = excluded.Contains(p.Name) || p.IsAdministrativelyDown
                })
                .OrderByDescending(p => p.Type == "DiscoveryService")
                .ThenBy(p => p.Excluded)
                .ThenBy(p => p.Name)
                .ToList();
        }
        else
        {
            _status.Peers = [];
        }

        var result = new RunResult
        {
            Status = scenario.Status,
            Error = scenario.Error,
            FlapFindings = scenario.FlapFindings ?? []
        };

        return Task.FromResult(result);
    }
}
