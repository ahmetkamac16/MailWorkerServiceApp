using MailWorkerServiceApp.Jobs;
using MailWorkerServiceApp.Options;
using Microsoft.Extensions.Options;

namespace MailWorkerServiceApp.Files;

public sealed class FileWorkflow(IOptions<WatcherSettings> watcherOptions)
{
    private const int MaxReadinessAttempts = 3;
    private static readonly TimeSpan ReadinessDelay =
        TimeSpan.FromMilliseconds(500);

    private readonly WatcherSettings _settings = watcherOptions.Value;

    public void EnsureDirectories()
    {
        Directory.CreateDirectory(_settings.ProcessingPath);
        Directory.CreateDirectory(_settings.ProcessedPath);
        Directory.CreateDirectory(_settings.FailedPath);
    }

    public DirectoryInfo[] GetPendingJobs()
    {
        return new DirectoryInfo(_settings.ProcessingPath).GetDirectories();
    }

    public void ArchiveJob(DirectoryInfo jobDirectory, string state)
    {
        var archivePath = state switch
        {
            "Sent" => _settings.ProcessedPath,
            "Failed" => _settings.FailedPath,
            _ => throw new ArgumentOutOfRangeException(nameof(state))
        };

        var destination = Path.Combine(archivePath, jobDirectory.Name);
        Directory.Move(jobDirectory.FullName, destination);
    }

    public async Task<string?> TryStageAsync(
        FileJob job,
        CancellationToken cancellationToken)
    {
        if (!await WaitUntilReadyAsync(job.FullPath, cancellationToken))
        {
            return null;
        }

        cancellationToken.ThrowIfCancellationRequested();

        var jobId = Guid.NewGuid().ToString("N");
        var readyDirectory = Path.Combine(
            _settings.ProcessingPath, jobId, "Ready");

        Directory.CreateDirectory(readyDirectory);

        var destinationPath = Path.Combine(
            readyDirectory, Path.GetFileName(job.FullPath));

        File.Move(job.FullPath, destinationPath);

        return destinationPath;
    }

    private static async Task<bool> WaitUntilReadyAsync(
        string fullPath,
        CancellationToken cancellationToken)
    {
        for (var attempt = 1; attempt <= MaxReadinessAttempts; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var file = new FileInfo(fullPath);
            var initialLength = file.Length;
            var initialWriteTime = file.LastWriteTimeUtc;

            await Task.Delay(ReadinessDelay, cancellationToken);

            file.Refresh();

            if (file.Length != initialLength ||
                file.LastWriteTimeUtc != initialWriteTime)
            {
                continue;
            }

            try
            {
                using var stream = new FileStream(
                    fullPath,
                    FileMode.Open,
                    FileAccess.Read,
                    FileShare.None);

                return true;
            }
            catch (FileNotFoundException)
            {
                throw;
            }
            catch (IOException) when (attempt < MaxReadinessAttempts)
            {
                // The file may still be in use. Check again on the next attempt.
            }
        }

        return false;
    }
}