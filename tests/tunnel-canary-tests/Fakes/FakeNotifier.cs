using TunnelCanary.Models;
using TunnelCanary.Services.Notifier;

namespace TunnelCanary.Tests.Fakes;

public record SentNotification(List<CheckFinding> Findings, bool IsRecovery, bool Success);

public class FakeNotifier : INotifier
{
    public List<SentNotification> Notifications { get; } = [];

    public Task NotifyAsync(CheckResult result, CancellationToken ct)
    {
        var clonedFindings = result.Findings
            .Select(f => new CheckFinding
            {
                Severity = f.Severity,
                Message = f.Message,
                PeerName = f.PeerName,
                Timestamp = f.Timestamp
            })
            .ToList();

        Notifications.Add(new SentNotification(clonedFindings, result.IsRecovery, result.Success));
        return Task.CompletedTask;
    }

    public Task SendTestAsync(CancellationToken ct) => Task.CompletedTask;
}
