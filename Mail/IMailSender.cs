namespace MailWorkerServiceApp.Mail;

public interface IMailSender
{
    Task<MailSendResult> SendAsync(
        MailRequest request,
        CancellationToken cancellationToken);
}