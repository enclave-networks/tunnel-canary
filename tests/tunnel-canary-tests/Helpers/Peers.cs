using TunnelCanary.Models;

namespace TunnelCanary.Tests.Helpers;

public static class Peers
{
    private static readonly StatusPeerTunnel DefaultTunnel = new(
        TunnelType.Direct, "Udp", "1.2.3.4:1234", "5.6.7.8:5678",
        DateTime.MinValue, 0, 0, 0, 0, 0);

    public static StatusPeer Connected(string systemId, string description = "", string type = "Regular")
        => new(systemId, Guid.Empty, type, "Active", false,
               DefaultTunnel, null, null, null, null, 5.0, null, 0,
               description, null, null, null, null, null);

    public static StatusPeer Disconnected(string systemId, string description = "", string type = "Regular")
        => new(systemId, Guid.Empty, type, "Active", false,
               null, null, null, null, null, 0, null, 0,
               description, null, null, null, null, null);

    public static StatusPeer DiscoveryService(string systemId, string description = "", bool connected = true)
        => connected
            ? Connected(systemId, description, "DiscoveryService")
            : Disconnected(systemId, description, "DiscoveryService");

    public static EnclaveStatus Status(params StatusPeer[] peers)
        => new(null, null, null, peers);
}
