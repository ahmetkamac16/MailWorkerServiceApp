using System.Threading.Channels;
using MailWorkerServiceApp.Options;
using Microsoft.Extensions.Options;

namespace MailWorkerServiceApp.Jobs;

public sealed class BackgroundJobQueue : IBackgroundJobQueue
{
    private readonly Channel<FileJob> _channel;
    private readonly object _gate = new();
    private readonly HashSet<string> _trackedPaths =
        new(StringComparer.OrdinalIgnoreCase);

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

    public FileJobEnqueueResult TryEnqueue(FileJob job)
    {
        lock (_gate)
        {
            if (_trackedPaths.Contains(job.FullPath))
            {
                return FileJobEnqueueResult.AlreadyTracked;
            }

            if (!_channel.Writer.TryWrite(job))
            {
                return FileJobEnqueueResult.QueueFull;
            }

            _trackedPaths.Add(job.FullPath);
            return FileJobEnqueueResult.Queued;
        }
    }

    public IAsyncEnumerable<FileJob> ReadAllAsync(
        CancellationToken cancellationToken)
    {
        return _channel.Reader.ReadAllAsync(cancellationToken);
    }

    public void Release(FileJob job)
    {
        lock (_gate)
        {
            _trackedPaths.Remove(job.FullPath);
        }
    }
}