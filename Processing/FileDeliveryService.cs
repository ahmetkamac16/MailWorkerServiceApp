using MailWorkerServiceApp.Mail;
using MailWorkerServiceApp.Options;
using Microsoft.Extensions.Options;

namespace MailWorkerServiceApp.Processing;

public sealed class FileDeliveryService(
    IMailSender mailSender,
    IOptions<WatcherSettings> watcherOptions,
    ProcessingStatistics statistics,
    ILogger<FileDeliveryService> logger)
{
    private readonly WatcherSettings _settings = watcherOptions.Value;

    public async Task DeliverAsync(
        string stagedPath,
        CancellationToken cancellationToken)
    {
        var file = new FileInfo(stagedPath);
        var readyDirectory = file.Directory!;
        var jobDirectory = readyDirectory.Parent!;
        var jobId = jobDirectory.Name;

        var subject = $"New file: {file.Name}";
        var body = $"""
            File name: {file.Name}
            Size: {file.Length} bytes
            Created at: {file.CreationTimeUtc:yyyy-MM-dd HH:mm:ss} UTC
            """;

        cancellationToken.ThrowIfCancellationRequested();

        var sendingPath = Path.Combine(jobDirectory.FullName, "Sending");
        Directory.Move(readyDirectory.FullName, sendingPath);

        var request = new MailRequest(
            subject,
            body,
            Path.Combine(sendingPath, file.Name));

        var result = await mailSender.SendAsync(request, cancellationToken);

        switch (result)
        {
            case MailSendResult.Accepted:
                statistics.RecordProcessed();

                ArchiveJob(jobDirectory, sendingPath, "Sent", _settings.ProcessedPath);

                logger.LogInformation(
                    "Job {JobId} completed for {FileName}.",
                    jobId,
                    file.Name);
                break;

            case MailSendResult.Rejected:
                statistics.RecordFailed();

                ArchiveJob(jobDirectory, sendingPath, "Failed", _settings.FailedPath);

                logger.LogError(
                    "Mail delivery failed for job {JobId}, file {FileName}.",
                    jobId,
                    file.Name);
                break;

            default:
                logger.LogWarning(
                    "Delivery result is unknown for job {JobId}. Review {SendingPath}.",
                    jobId,
                    sendingPath);
                break;
        }
    }

    private static void ArchiveJob(
        DirectoryInfo jobDirectory,
        string sendingPath,
        string finalState,
        string archivePath)
    {
        var finalStatePath = Path.Combine(jobDirectory.FullName, finalState);
        Directory.Move(sendingPath, finalStatePath);

        var destinationPath = Path.Combine(archivePath, jobDirectory.Name);
        Directory.Move(jobDirectory.FullName, destinationPath);
    }
}