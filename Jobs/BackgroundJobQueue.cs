using System.Threading.Channels;
using MailWorkerServiceApp.Options;
using Microsoft.Extensions.Options;

namespace MailWorkerServiceApp.Jobs;

public sealed class BackgroundJobQueue : IBackgroundJobQueue
{
    private readonly Channel<FileJob> _channel;

    public BackgroundJobQueue(IOptions<WatcherSettings> watcherOptions)
    {
        var channelOptions = new BoundedChannelOptions(
            watcherOptions.Value.QueueCapacity)
        {
            SingleReader = true,
            SingleWriter = false,
            FullMode = BoundedChannelFullMode.Wait
        };

        _channel = Channel.CreateBounded<FileJob>(channelOptions);
    }

    public bool TryEnqueue(FileJob job)
    {
        return _channel.Writer.TryWrite(job);
    }

    public IAsyncEnumerable<FileJob> ReadAllAsync(
        CancellationToken cancellationToken)
    {
        return _channel.Reader.ReadAllAsync(cancellationToken);
    }
}