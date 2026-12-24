namespace MailWorkerServiceApp.Jobs;

public interface IBackgroundJobQueue
{
    bool TryEnqueue(FileJob job);

    IAsyncEnumerable<FileJob> ReadAllAsync(
        CancellationToken cancellationToken);
}