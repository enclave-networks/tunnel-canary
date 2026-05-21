using System.Collections.Concurrent;
using TunnelCanary.Services;

namespace TunnelCanary.Models;

public class Status
{
    private volatile StatusSnapshot _snapshot = new(CheckStage.Idle, null, DateTime.UtcNow);

    public StatusSnapshot Current => _snapshot;

    public ConcurrentDictionary<string, MonitoredComponent> Components { get; } = new(StringComparer.OrdinalIgnoreCase);

    public bool InfrastructureAlerted { get; set; }

    public CheckResult? LastResult { get; set; }

    private volatile IReadOnlyList<Peer> _peers = [];

    public IReadOnlyList<Peer> Peers
    {
        get => _peers;
        set
        {
            _peers = value;
            _broadcast.Notify();
        }
    }

    private readonly ConcurrentQueue<LogEntry> _logs = new();

    public IReadOnlyCollection<LogEntry> RecentLogs => _logs;

    private int _checkCount;

    public int CheckCount => _checkCount;

    private readonly StatusBroadcast _broadcast;

    public Status(StatusBroadcast broadcast)
    {
        _broadcast = broadcast;
    }

    public void SetStatus(CheckStage stage, string? detail = null)
    {
        _snapshot = new StatusSnapshot(stage, detail, DateTime.UtcNow);
        _broadcast.Notify();
    }

    public void IncrementCheckCount()
    {
        Interlocked.Increment(ref _checkCount);
        _broadcast.Notify();
    }

    public void Log(DateTime timestamp, string message)
    {
        _logs.Enqueue(new LogEntry(timestamp, message));

        while (_logs.Count > 128)
        {
            _logs.TryDequeue(out _);
        }

        _broadcast.Notify();
    }
}

public record StatusSnapshot(CheckStage Stage, string? Detail, DateTime ChangedAt);

public record Peer
{
    public string Name { get; init; } = string.Empty;
    public string SystemId { get; init; } = string.Empty;
    public string Type { get; init; } = string.Empty;
    public bool Connected { get; init; }
    public string State { get; init; } = string.Empty;
    public string? Endpoint { get; init; }
    public bool Relayed { get; init; }
    public double RoundTripTime { get; init; }
    public bool Excluded { get; init; }
}

public record LogEntry(DateTime Timestamp, string Message);

public enum CheckStage
{
    Idle,
    Starting,
    WaitingForContainer,
    Monitoring,
    Evaluating,
    Stopping,
    Paused
}
