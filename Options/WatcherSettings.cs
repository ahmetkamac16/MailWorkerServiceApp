namespace MailWorkerServiceApp.Options
{
    public class WatcherSettings
    {
        public const string SectionName = "Watcher";
        public string RootPath { get; set; } = string.Empty;
        public int QueueCapacity { get; set; }

        public string InboxPath => Path.Combine(RootPath, "Inbox");
        public string ProcessingPath => Path.Combine(RootPath, "Processing");
        public string ProcessedPath => Path.Combine(RootPath, "Processed");
        public string FailedPath => Path.Combine(RootPath, "Failed");

    }
}
