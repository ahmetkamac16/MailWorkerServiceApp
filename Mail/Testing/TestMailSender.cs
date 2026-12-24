namespace MailWorkerServiceApp.Mail.Testing;

public sealed class TestMailSender(
    ILogger<TestMailSender> logger) : IMailSender
{
    public async Task<MailSendResult> SendAsync(
        MailRequest request,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (request.AttachmentPath is null)
        {
            throw new InvalidOperationException(
                "A file attachment is required for this test.");
        }

        await using var attachment = File.OpenRead(request.AttachmentPath);
        await attachment.CopyToAsync(Stream.Null, cancellationToken);

        var fileName = Path.GetFileName(request.AttachmentPath);

        var result = fileName.ToLowerInvariant() switch
        {
            "failed.txt" => MailSendResult.Rejected,
            "unknown.txt" => MailSendResult.Unknown,
            _ => MailSendResult.Accepted
        };

        logger.LogInformation(
            "Test mail for {FileName}. Attachment size: {Size} bytes. Result: {Result}.",
            fileName,
            attachment.Length,
            result);

        return result;
    }
}