using MailWorkerServiceApp.Jobs;
using MailWorkerServiceApp.Options;
using Microsoft.Extensions.Options;

namespace MailWorkerServiceApp.Files;

public sealed class FolderWatcherService(
    IBackgroundJobQueue jobQueue,
    IOptions<WatcherSettings> watcherOptions,
    ILogger<FolderWatcherService> logger) : BackgroundService
{
    private static readonly TimeSpan ScanInterval = TimeSpan.FromSeconds(10);

    protected override async Task ExecuteAsync(
        CancellationToken stoppingToken)
    {
        var inboxPath = watcherOptions.Value.InboxPath;
        Directory.CreateDirectory(inboxPath);

        using var watcher = new FileSystemWatcher(inboxPath)
        {
            IncludeSubdirectories = false,
            NotifyFilter = NotifyFilters.FileName
        };

        watcher.Created += (_, args) =>
            OnFileArrived(args.FullPath, stoppingToken);

        watcher.Renamed += (_, args) =>
            OnFileArrived(args.FullPath, stoppingToken);

        watcher.Error += (_, args) =>
            logger.LogWarning(
                args.GetException(),
                "Folder watcher reported an error for {InboxPath}. The scan will retry.",
                inboxPath);

        watcher.EnableRaisingEvents = true;
        logger.LogInformation("Watching inbox {InboxPath}.", inboxPath);

        using var timer = new PeriodicTimer(ScanInterval);

        ScanInbox(inboxPath, stoppingToken);

        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            ScanInbox(inboxPath, stoppingToken);
        }
    }

    private void OnFileArrived(
        string fullPath,
        CancellationToken stoppingToken)
    {
        if (!stoppingToken.IsCancellationRequested && File.Exists(fullPath))
        {
            QueueFile(fullPath);
        }
    }

    private void ScanInbox(
        string inboxPath,
        CancellationToken stoppingToken)
    {
        try
        {
            foreach (var fullPath in Directory.EnumerateFiles(inboxPath))
            {
                stoppingToken.ThrowIfCancellationRequested();

                if (QueueFile(fullPath) == FileJobEnqueueResult.QueueFull)
                {
                    logger.LogWarning(
                        "File queue is full. The inbox scan will retry later.");
                    break;
                }
            }
        }
        catch (IOException exception)
        {
            logger.LogWarning(
                exception,
                "Could not scan inbox {InboxPath}.",
                inboxPath);
        }
        catch (UnauthorizedAccessException exception)
        {
            logger.LogWarning(
                exception,
                "Access denied while scanning inbox {InboxPath}.",
                inboxPath);
        }
    }

    private FileJobEnqueueResult QueueFile(string fullPath)
    {
        var job = new FileJob(Path.GetFullPath(fullPath));
        var result = jobQueue.TryEnqueue(job);

        if (result == FileJobEnqueueResult.Queued)
        {
            logger.LogInformation(
                "File job queued for {FileName}.",
                Path.GetFileName(job.FullPath));
        }

        return result;
    }
}