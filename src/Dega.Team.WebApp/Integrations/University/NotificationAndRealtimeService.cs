using System.Net;
using System.Net.Mail;

namespace Dega.Team.WebApp.Integrations.University;

public interface IEmailNotificationService
{
    Task SendNotificationEmailAsync(string toEmail, string subject, string body);
}

public class EmailNotificationService(IConfiguration config, ILogger<EmailNotificationService> logger) : IEmailNotificationService
{
    public async Task SendNotificationEmailAsync(string toEmail, string subject, string body)
    {
        if (string.IsNullOrWhiteSpace(toEmail) || !toEmail.Contains('@')) return;

        var senderEmail = config["Email:Sender"] ?? "degateamsupport@gmail.com";
        var appPassword = (config["Email:AppPassword"] ?? "").Replace(" ", "");

        if (string.IsNullOrWhiteSpace(appPassword))
        {
            logger.LogInformation("[EMAIL MOCK -> {To}] {Subject}: {Body}", toEmail, subject, body);
            return;
        }

        try
        {
            using var smtp = new SmtpClient("smtp.gmail.com", 587)
            {
                Credentials = new NetworkCredential(senderEmail, appPassword),
                EnableSsl = true
            };

            var mail = new MailMessage(senderEmail, toEmail, subject, body) { IsBodyHtml = true };
            await smtp.SendMailAsync(mail);
        }
        catch (Exception ex)
        {
            logger.LogWarning("Ошибка отправки письма на {To}: {Msg}", toEmail, ex.Message);
        }
    }
}
