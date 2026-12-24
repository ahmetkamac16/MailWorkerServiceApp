namespace MailWorkerServiceApp.Jobs;

public interface IBackgroundJobQueue
{
    FileJobEnqueueResult TryEnqueue(FileJob job);
    IAsyncEnumerable<FileJob> ReadAllAsync(
        CancellationToken cancellationToken);
    void Release(FileJob job);
}