using System.Threading.Channels;

namespace TunnelCanary.Services;

public class StatusBroadcast
{
    private readonly Lock _lock = new();
    private readonly List<ChannelWriter<byte>> _writers = [];

    public void Notify()
    {
        lock (_lock)
        {
            _writers.RemoveAll(w => !w.TryWrite(0));
        }
    }

    public StatusSubscription Subscribe()
    {
        var channel = Channel.CreateBounded<byte>(new BoundedChannelOptions(1)
        {
            FullMode = BoundedChannelFullMode.DropOldest,
            SingleReader = true,
            SingleWriter = false
        });

        lock (_lock)
        {
            _writers.Add(channel.Writer);
        }

        return new StatusSubscription(channel.Reader, channel.Writer);
    }

    public void Unsubscribe(StatusSubscription subscription)
    {
        lock (_lock)
        {
            _writers.Remove(subscription.Writer);
        }

        subscription.Writer.TryComplete();
    }
}

public record StatusSubscription(ChannelReader<byte> Reader, ChannelWriter<byte> Writer);
