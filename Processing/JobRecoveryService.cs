using MailWorkerServiceApp.Files;

namespace MailWorkerServiceApp.Processing;

public sealed class JobRecoveryService(
    FileWorkflow fileWorkflow,
    ILogger<JobRecoveryService> logger,
    FileDeliveryService? fileDelivery = null)
{
    public async Task RecoverAsync(CancellationToken cancellationToken)
    {
        foreach (var job in fileWorkflow.GetPendingJobs())
        {
            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                await RecoverJobAsync(job, cancellationToken);
            }
            catch (Exception exception) when (
                exception is IOException or UnauthorizedAccessException)
            {
                logger.LogWarning(
                    exception,
                    "Could not recover job {JobId}.",
                    job.Name);
            }
        }
    }

    private async Task RecoverJobAsync(
        DirectoryInfo job,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParseExact(job.Name, "N", out _) || IsLink(job))
        {
            logger.LogWarning(
                "Skipping unexpected job folder {Path}.",
                job.FullName);
            return;
        }

        var entries = job.GetFileSystemInfos();

        if (entries.Length != 1 ||
            entries[0] is not DirectoryInfo state ||
            IsLink(state))
        {
            logger.LogWarning(
                "Invalid state for job {JobId}. Review required.",
                job.Name);
            return;
        }

        var files = state.GetFileSystemInfos();

        if (files.Length != 1 ||
            files[0] is not FileInfo file ||
            IsLink(file))
        {
            logger.LogWarning(
                "Invalid contents for job {JobId}. Review required.",
                job.Name);
            return;
        }

        cancellationToken.ThrowIfCancellationRequested();

        switch (state.Name)
        {
            case "Ready" when fileDelivery is not null:
                logger.LogInformation(
                    "Resuming ready job {JobId}.",
                    job.Name);

                await fileDelivery.DeliverAsync(
                    file.FullName, cancellationToken);
                break;

            case "Ready":
                logger.LogInformation(
                    "Job {JobId} remains ready because delivery is disabled.",
                    job.Name);
                break;

            case "Sent":
            case "Failed":
                fileWorkflow.ArchiveJob(job, state.Name);

                logger.LogInformation(
                    "Archived job {JobId} from state {State}.",
                    job.Name,
                    state.Name);
                break;

            case "Sending":
                logger.LogWarning(
                    "Job {JobId} is still in Sending. Review required.",
                    job.Name);
                break;

            default:
                logger.LogWarning(
                    "Unknown state {State} for job {JobId}. Review required.",
                    state.Name,
                    job.Name);
                break;
        }
    }

    private static bool IsLink(FileSystemInfo entry) =>
        (entry.Attributes & FileAttributes.ReparsePoint) != 0;
}