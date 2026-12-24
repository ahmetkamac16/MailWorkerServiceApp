namespace MailWorkerServiceApp.Jobs;

public enum FileJobEnqueueResult
{
    Queued,
    AlreadyTracked,
    QueueFull
}