using MailWorkerServiceApp;
using MailWorkerServiceApp.Options;

var builder = Host.CreateApplicationBuilder(args);

builder.Services.AddOptions<SmtpSettings>()
    .BindConfiguration(SmtpSettings.SectionName)
    .Validate(settings => !string.IsNullOrWhiteSpace(settings.Host),
        "SMTP host is required.")
    .Validate(settings => settings.Port is > 0 and <= 65535,
        "SMTP port is invalid.")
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

builder.Services.AddHostedService<Worker>();

var host = builder.Build();
host.Run();
