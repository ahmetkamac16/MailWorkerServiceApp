using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using MailWorkerServiceApp.Options;
using Microsoft.Extensions.Options;
using MimeKit;
using MimeKit.Utils;
using System.Net.Sockets;

namespace MailWorkerServiceApp.Mail;

public sealed class SmtpMailSender(
    IOptions<SmtpSettings> smtpOptions,
    ILogger<SmtpMailSender> logger) : IMailSender
{
    private const int MaxRetries = 3;
    private readonly SmtpSettings _settings = smtpOptions.Value;

    public async Task<MailSendResult> SendAsync(
        MailRequest request,
        CancellationToken cancellationToken)
    {
        var messageId = MimeUtils.GenerateMessageId();

        for (var attempt = 1; ; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var sending = false;

            try
            {
                var message = await CreateMessageAsync(
                    request, messageId, cancellationToken);

                using var client = new SmtpClient
                {
                    Timeout = 30_000
                };

                await client.ConnectAsync(
                    _settings.Host,
                    _settings.Port,
                    SecureSocketOptions.StartTls,
                    cancellationToken);

                await client.AuthenticateAsync(
                    _settings.SenderEmail,
                    _settings.Password,
                    cancellationToken);

                sending = true;
                await client.SendAsync(message, cancellationToken);

                logger.LogInformation(
                    "SMTP accepted message {MessageId} on attempt {Attempt}.",
                    messageId,
                    attempt);

                await DisconnectAsync(client, cancellationToken);
                return MailSendResult.Accepted;
            }
            catch (OperationCanceledException)
                when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (SmtpCommandException exception)
            {
                var statusCode = (int)exception.StatusCode;

                logger.LogWarning(
                    "SMTP returned {StatusCode} for message {MessageId} on attempt {Attempt}.",
                    statusCode,
                    messageId,
                    attempt);

                if (statusCode is < 400 or >= 500)
                {
                    return MailSendResult.Rejected;
                }
            }
            catch (Exception exception) when (
                !sending && exception is IOException or SocketException
                    or TimeoutException or SmtpProtocolException)
            {
                logger.LogWarning(
                    "Could not prepare or connect for message {MessageId} on attempt {Attempt}. Error: {ErrorType}.",
                    messageId,
                    attempt,
                    exception.GetType().Name);
            }
            catch (Exception exception)
            {
                var result = sending
                    ? MailSendResult.Unknown
                    : MailSendResult.Rejected;

                logger.LogError(
                    "SMTP failed for message {MessageId}. Result: {Result}. Error: {ErrorType}.",
                    messageId,
                    result,
                    exception.GetType().Name);

                return result;
            }

            if (attempt > MaxRetries)
            {
                logger.LogError(
                    "SMTP retry limit reached for message {MessageId}.",
                    messageId);

                return MailSendResult.Rejected;
            }

            var delay = TimeSpan.FromSeconds(Math.Pow(2, attempt));

            logger.LogWarning(
                "Retrying message {MessageId} in {DelaySeconds} seconds. Retry {Retry}/{MaxRetries}.",
                messageId,
                delay.TotalSeconds,
                attempt,
                MaxRetries);

            await Task.Delay(delay, cancellationToken);
        }
    }

    private async Task<MimeMessage> CreateMessageAsync(
        MailRequest request,
        string messageId,
        CancellationToken cancellationToken)
    {
        var message = new MimeMessage
        {
            MessageId = messageId,
            Subject = request.Subject
        };

        message.From.Add(MailboxAddress.Parse(_settings.SenderEmail));
        message.To.Add(MailboxAddress.Parse(_settings.RecipientEmail));

        var body = new BodyBuilder
        {
            TextBody = request.Body
        };

        if (request.AttachmentPath is not null)
        {
            await body.Attachments.AddAsync(
                request.AttachmentPath,
                cancellationToken);
        }

        message.Body = body.ToMessageBody();
        return message;
    }

    private async Task DisconnectAsync(
        SmtpClient client,
        CancellationToken cancellationToken)
    {
        try
        {
            await client.DisconnectAsync(true, cancellationToken);
        }
        catch (Exception exception)
        {
            logger.LogWarning(
                "SMTP disconnect failed after acceptance. Error: {ErrorType}.",
                exception.GetType().Name);
        }
    }
}