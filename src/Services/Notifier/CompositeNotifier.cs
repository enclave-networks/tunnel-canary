using TunnelCanary.Configuration;
using TunnelCanary.Data;
using TunnelCanary.Models;

namespace TunnelCanary.Services.Notifier;

public class CompositeNotifier : INotifier
{
    private readonly JsonStateStore _store;
    private readonly SlackNotifier _slack;
    private readonly PushoverNotifier _pushover;
    private readonly NtfyNotifier _ntfy;
    private readonly ILogger<CompositeNotifier> _logger;

    public CompositeNotifier(
        JsonStateStore store,
        SlackNotifier slack,
        PushoverNotifier pushover,
        NtfyNotifier ntfy,
        ILogger<CompositeNotifier> logger)
    {
        _store = store;
        _slack = slack;
        _pushover = pushover;
        _ntfy = ntfy;
        _logger = logger;
    }

    public Task NotifyAsync(CheckResult result, CancellationToken ct) =>
        ForEachEnabledChannelAsync(channel => channel.Type switch
        {
            NotificationChannelType.Slack => _slack.NotifyAsync(channel, result, ct),
            NotificationChannelType.Pushover => _pushover.NotifyAsync(channel, result, ct),
            NotificationChannelType.Ntfy => _ntfy.NotifyAsync(channel, result, ct),
            _ => Task.CompletedTask
        });

    public Task SendTestAsync(CancellationToken ct) =>
        ForEachEnabledChannelAsync(channel => channel.Type switch
        {
            NotificationChannelType.Slack => _slack.SendTestAsync(channel, ct),
            NotificationChannelType.Pushover => _pushover.SendTestAsync(channel, ct),
            NotificationChannelType.Ntfy => _ntfy.SendTestAsync(channel, ct),
            _ => Task.CompletedTask
        });

    private async Task ForEachEnabledChannelAsync(Func<NotificationChannel, Task> action)
    {
        foreach (var channel in _store.State.NotificationChannels.Where(c => c.Enabled))
        {
            try
            {
                await action(channel);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to send notification via {Type} channel {Id}", channel.Type, channel.Id);
            }
        }
    }
}
