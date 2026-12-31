using System.Text;
using MailWorkerServiceApp.Mail;
using MailWorkerServiceApp.Options;
using MailWorkerServiceApp.Processing;
using Microsoft.Extensions.Options;

namespace MailWorkerServiceApp.Summary;

public sealed class SummaryMailWorker(
    IMailSender mailSender,
    ProcessingStatistics statistics,
    IOptions<SummarySettings> summaryOptions,
    TimeProvider timeProvider,
    ILogger<SummaryMailWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(
        CancellationToken stoppingToken)
    {
        var interval = TimeSpan.FromMinutes(
            summaryOptions.Value.IntervalMinutes);

        using var timer = new PeriodicTimer(interval, timeProvider);
        var pendingPeriods = new List<ProcessingPeriod>();

        logger.LogInformation(
            "Summary worker started. Interval: {IntervalMinutes} minutes.",
            interval.TotalMinutes);

        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                var period = statistics.ClosePeriod();
                pendingPeriods.Add(period);

                logger.LogInformation(
                    "Summary period closed. Processed: {Processed}. Failed: {Failed}. Periods in report: {PeriodCount}.",
                    period.Processed,
                    period.Failed,
                    pendingPeriods.Count);

                var request = CreateSummary(pendingPeriods);
                var result = await mailSender.SendAsync(request, stoppingToken);

                switch (result)
                {
                    case MailSendResult.Accepted:
                        logger.LogInformation(
                            "Summary accepted for {PeriodCount} period(s).",
                            pendingPeriods.Count);

                        pendingPeriods.Clear();
                        break;

                    case MailSendResult.Rejected:
                        logger.LogWarning(
                            "Summary rejected. The next report will include {PeriodCount} pending period(s).",
                            pendingPeriods.Count);
                        break;

                    default:
                        logger.LogWarning(
                            "Summary delivery is uncertain for {PeriodCount} period(s).",
                            pendingPeriods.Count);

                        pendingPeriods.Clear();
                        break;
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
            logger.LogInformation("Summary worker stopped.");
        }
    }

    private static MailRequest CreateSummary(
        IReadOnlyList<ProcessingPeriod> periods)
    {
        var latest = periods[^1];
        var uptime = TimeSpan.FromSeconds((long)latest.Uptime.TotalSeconds);

        var body = new StringBuilder();
        body.AppendLine($"Service uptime: {uptime:c}");
        body.AppendLine();

        foreach (var period in periods)
        {
            body.AppendLine(
                $"{period.StartUtc:yyyy-MM-dd HH:mm:ss} - " +
                $"{period.EndUtc:yyyy-MM-dd HH:mm:ss} UTC");

            body.AppendLine($"Processed: {period.Processed}");
            body.AppendLine($"Failed: {period.Failed}");
            body.AppendLine();
        }

        return new MailRequest(
            $"Mail Worker summary - {latest.EndUtc:yyyy-MM-dd HH:mm:ss} UTC",
            body.ToString());
    }
}