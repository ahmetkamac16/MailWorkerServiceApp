using MailWorkerServiceApp.Files;
using MailWorkerServiceApp.Mail;

namespace MailWorkerServiceApp.Processing;

public sealed class FileDeliveryService(
    IMailSender mailSender,
    FileWorkflow fileWorkflow,
    ProcessingStatistics statistics,
    ILogger<FileDeliveryService> logger)
{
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
                Directory.Move(sendingPath, Path.Combine(jobDirectory.FullName, "Sent"));
                fileWorkflow.ArchiveJob(jobDirectory, "Sent");

                logger.LogInformation(
                    "Job {JobId} completed for {FileName}.",
                    jobId,
                    file.Name);
                break;

            case MailSendResult.Rejected:
                statistics.RecordFailed();
                Directory.Move(sendingPath, Path.Combine(jobDirectory.FullName, "Failed"));
                fileWorkflow.ArchiveJob(jobDirectory, "Failed");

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
}