using TunnelCanary.Configuration;

namespace TunnelCanary.Data;

public class AppState
{
    public List<string> ExcludedSystemIds { get; set; } = [];

    public List<NotificationChannel> NotificationChannels { get; set; } = [];
}
