namespace MailWorkerServiceApp.Processing;

public sealed record ProcessingPeriod(
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    long Processed,
    long Failed,
    TimeSpan Uptime);

public sealed class ProcessingStatistics
{
    private readonly object _gate = new();
    private readonly TimeProvider _timeProvider;
    private readonly long _startedAt;

    private DateTimeOffset _periodStartUtc;
    private long _processed;
    private long _failed;

    public ProcessingStatistics(TimeProvider timeProvider)
    {
        _timeProvider = timeProvider;
        _startedAt = timeProvider.GetTimestamp();
        _periodStartUtc = timeProvider.GetUtcNow();
    }

    public void RecordProcessed()
    {
        lock (_gate)
        {
            _processed++;
        }
    }

    public void RecordFailed()
    {
        lock (_gate)
        {
            _failed++;
        }
    }

    public ProcessingPeriod ClosePeriod()
    {
        lock (_gate)
        {
            var endUtc = _timeProvider.GetUtcNow();

            var period = new ProcessingPeriod(
                _periodStartUtc,
                endUtc,
                _processed,
                _failed,
                _timeProvider.GetElapsedTime(_startedAt));

            _periodStartUtc = endUtc;
            _processed = 0;
            _failed = 0;

            return period;
        }
    }
}