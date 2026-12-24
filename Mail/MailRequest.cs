namespace MailWorkerServiceApp.Mail;

public sealed record MailRequest(
    string Subject,
    string Body,
    string? AttachmentPath = null);