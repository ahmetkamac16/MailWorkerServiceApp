using MailWorkerServiceApp.Files;
using MailWorkerServiceApp.Jobs;

namespace MailWorkerServiceApp.Processing;

public sealed class JobProcessorService(
    IBackgroundJobQueue jobQueue,
    FileWorkflow fileWorkflow,
    ILogger<JobProcessorService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(
        CancellationToken stoppingToken)
    {
        fileWorkflow.EnsureDirectories();

        logger.LogInformation("Job processor started.");

        try
        {
            await foreach (var job in jobQueue.ReadAllAsync(stoppingToken))
            {
                try
                {
                    await ProcessJobAsync(job, stoppingToken);
                }
                finally
                {
                    jobQueue.Release(job);
                }
            }
        }
        catch (OperationCanceledException)
            when (stoppingToken.IsCancellationRequested)
        {
            // The host is stopping.
        }
        finally
        {
            logger.LogInformation("Job processor stopped.");
        }
    }

    private async Task ProcessJobAsync(
        FileJob job,
        CancellationToken cancellationToken)
    {
        var fileName = Path.GetFileName(job.FullPath);

        try
        {
            var stagedPath = await fileWorkflow.TryStageAsync(
                job, cancellationToken);

            if (stagedPath is null)
            {
                logger.LogInformation(
                    "File {FileName} is still changing. The inbox scan will retry.",
                    fileName);

                return;
            }

            logger.LogInformation(
                "File {FileName} is ready for processing at {StagedPath}.",
                fileName,
                stagedPath);
        }
        catch (FileNotFoundException)
        {
            logger.LogInformation(
                "File {FileName} is no longer in the inbox.",
                fileName);
        }
        catch (IOException exception)
        {
            logger.LogWarning(
                exception,
                "Could not stage file {FileName}. The inbox scan will retry.",
                fileName);
        }
        catch (UnauthorizedAccessException exception)
        {
            logger.LogError(
                exception,
                "Access denied while staging file {FileName}.",
                fileName);
        }
    }
}