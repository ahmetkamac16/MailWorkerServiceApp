using MailWorkerServiceApp.Options;
using Microsoft.Extensions.Options;

namespace MailWorkerServiceApp
{
    public class Worker(
        ILogger<Worker> logger,
        IOptions<SummarySettings> summaryOptions) : BackgroundService
    {
        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            logger.LogInformation("Worker started.");

            try
            {
                await Task.Delay(
                    Timeout.InfiniteTimeSpan, stoppingToken);
            }
            catch (OperationCanceledException)
                when (stoppingToken.IsCancellationRequested)
            {
                logger.LogInformation("Worker stopped.");
            }
        }
    }
}
