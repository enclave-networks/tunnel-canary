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

    // The activity log is bounded by age, not by entry count. This is the only value that controls how far
    // back the dashboard log reaches: the server keeps everything younger than this and the browser shows
    // exactly what the server holds. There is deliberately no separate entry cap, so a very noisy failure
    // (for example a status poll failing every second for hours) will grow the log, and the whole log is
    // serialised into every status push, so a long-running failure makes each push proportionally larger.
    private static readonly TimeSpan LogRetention = TimeSpan.FromHours(24);

    private readonly ConcurrentQueue<LogEntry> _logs = new();

    public IReadOnlyCollection<LogEntry> RecentLogs
    {
        get
        {
            // Pruned on read as well as on write so that a quiet period, where nothing new is logged,
            // still lets old entries fall out of the window the dashboard sees.
            PruneExpiredLogs();

            return _logs;
        }
    }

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
        // Each entry records which check cycle it was written during so the dashboard can draw a divider
        // between cycles. The count is incremented after a cycle completes, so entries written during
        // the pause before the next check are grouped with that next check.
        _logs.Enqueue(new LogEntry(timestamp, message, _checkCount));

        PruneExpiredLogs();

        _broadcast.Notify();
    }

    private void PruneExpiredLogs()
    {
        var cutoff = DateTime.UtcNow - LogRetention;

        // Entries are enqueued in time order, so once the oldest entry is inside the window the rest are too.
        while (_logs.TryPeek(out var oldest) && oldest.Timestamp < cutoff)
        {
            _logs.TryDequeue(out _);
        }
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

public record LogEntry(DateTime Timestamp, string Message, int CheckNumber);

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
