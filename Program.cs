using MailWorkerServiceApp;
using MailWorkerServiceApp.Options;
using MailWorkerServiceApp.Jobs;
using MailWorkerServiceApp.Files;
using MailWorkerServiceApp.Processing;
using MailWorkerServiceApp.Mail;
using MailWorkerServiceApp.Mail.Testing;
using Serilog;

var builder = Host.CreateApplicationBuilder(args);

Log.Logger = new LoggerConfiguration()
    .ReadFrom.Configuration(builder.Configuration)
    .CreateLogger();


try
{

    builder.Services.AddSerilog();

    var smtpEnabled = !builder.Environment.IsEnvironment("MailTest")
    && builder.Configuration.GetValue<bool>("Smtp:Enabled");

    if (builder.Environment.IsEnvironment("MailTest"))
    {
        var testRootPath = Path.Combine(
            Path.GetTempPath(),
            "MailWorkerServiceApp",
            Guid.NewGuid().ToString("N"));

        builder.Configuration["Watcher:RootPath"] = testRootPath;

        builder.Services.AddSingleton<IMailSender, TestMailSender>();
        builder.Services.AddSingleton<FileDeliveryService>();

        Log.Information("Mail test root: {RootPath}", testRootPath);
    }
    else if (smtpEnabled)
    {
        builder.Services.AddSingleton<IMailSender, SmtpMailSender>();
        builder.Services.AddSingleton<FileDeliveryService>();

        Log.Information("Gmail SMTP delivery enabled.");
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

    builder.Services.AddHostedService<JobProcessorService>();
    builder.Services.AddHostedService<FolderWatcherService>();
    builder.Services.AddHostedService<Worker>();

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

