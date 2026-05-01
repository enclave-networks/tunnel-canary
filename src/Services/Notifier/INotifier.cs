using TunnelCanary.Models;

namespace TunnelCanary.Services.Notifier;

public interface INotifier
{
    Task NotifyAsync(CheckResult result, CancellationToken ct);
    Task SendTestAsync(CancellationToken ct);
}
