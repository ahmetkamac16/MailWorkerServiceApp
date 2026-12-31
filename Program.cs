using MailWorkerServiceApp;
using MailWorkerServiceApp.Options;
using MailWorkerServiceApp.Jobs;
using MailWorkerServiceApp.Files;
using MailWorkerServiceApp.Processing;
using MailWorkerServiceApp.Mail;
using MailWorkerServiceApp.Mail.Testing;
using MailWorkerServiceApp.Summary;
using Serilog;

var builder = Host.CreateApplicationBuilder(args);

builder.Services.AddWindowsService(options =>
{
    options.ServiceName = "MailWorkerServiceApp";
});

Log.Logger = new LoggerConfiguration()
    .ReadFrom.Configuration(builder.Configuration)
    .CreateLogger();


try
{

    builder.Services.AddSerilog();

    var isMailTest = builder.Environment.IsEnvironment("MailTest");
    var smtpEnabled = !isMailTest
        && builder.Configuration.GetValue<bool>("Smtp:Enabled");

    if (isMailTest)
    {
        var runId = builder.Configuration["MailTest:RunId"]
            ?? Guid.NewGuid().ToString("N");

        if (!Guid.TryParseExact(runId, "N", out var testId))
        {
            throw new InvalidOperationException(
                "MailTest:RunId must be a GUID in N format.");
        }

        var testRootPath = Path.Combine(
            Path.GetTempPath(),
            "MailWorkerServiceApp",
            testId.ToString("N"));

        builder.Configuration["Watcher:RootPath"] = testRootPath;

        builder.Services.AddSingleton<IMailSender, TestMailSender>();

        Log.Information("Mail test root: {RootPath}", testRootPath);
    }
    else if (smtpEnabled)
    {
        builder.Services.AddSingleton<IMailSender, SmtpMailSender>();

        Log.Information("Gmail SMTP delivery enabled.");
    }

    if (isMailTest || smtpEnabled)
    {
        builder.Services.AddSingleton<TimeProvider>(TimeProvider.System);
        builder.Services.AddSingleton<ProcessingStatistics>();
        builder.Services.AddSingleton<FileDeliveryService>();
        builder.Services.AddHostedService<SummaryMailWorker>();
    }

    builder.Services.AddOptions<SmtpSettings>()
        .BindConfiguration(SmtpSettings.SectionName)
        .Validate(settings => !string.IsNullOrWhiteSpace(settings.Host),
            "SMTP host is required.")
        .Validate(settings => settings.Port is > 0 and <= 65535,
            "SMTP port is invalid.")
        .Validate(settings => !smtpEnabled ||
            System.Net.Mail.MailAddress.TryCreate(settings.SenderEmail, out _),
            "A valid sender email is required.")
        .Validate(settings => !smtpEnabled ||
            System.Net.Mail.MailAddress.TryCreate(settings.RecipientEmail, out _),
            "A valid recipient email is required.")
        .Validate(settings => !smtpEnabled ||
            !string.IsNullOrWhiteSpace(settings.Password),
            "An SMTP app password is required.")
        .ValidateOnStart();

    builder.Services.AddOptions<WatcherSettings>()
        .BindConfiguration(WatcherSettings.SectionName)
        .Validate(settings => Path.IsPathFullyQualified(settings.RootPath),
            "Root path must be an absolute path.")
        .Validate(settings => settings.QueueCapacity > 0,
            "Queue capacity must be greater than zero.")
        .ValidateOnStart();

    builder.Services.AddOptions<SummarySettings>()
        .BindConfiguration(SummarySettings.SectionName)
        .Validate(settings => settings.IntervalMinutes > 0,
            "Summary interval must be greater than zero.")
        .ValidateOnStart();

    builder.Services.AddSingleton<IBackgroundJobQueue, BackgroundJobQueue>();
    builder.Services.AddSingleton<FileWorkflow>();
    builder.Services.AddSingleton<JobRecoveryService>();

    builder.Services.AddHostedService<JobProcessorService>();
    builder.Services.AddHostedService<FolderWatcherService>();

    var host = builder.Build();

    Log.Information("Mail Worker Service starting.");

    await host.RunAsync();
}

catch (Exception exception)
{
    Log.Fatal(exception, "Mail Worker Service terminated unexpectedly.");
    Environment.ExitCode = 1;
}

finally
{
    await Log.CloseAndFlushAsync();
}

