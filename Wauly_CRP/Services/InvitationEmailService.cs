using System.Net;
using System.Net.Mail;
using Microsoft.Extensions.Options;
using Wauly_CRP.Models;
namespace Wauly_CRP.Services
{
    public class InvitationEmailService
    {
        private readonly EmailSettings _settings;

        public InvitationEmailService(
            IOptions<EmailSettings> settings)
        {
            _settings = settings.Value;
        }

        public async Task SendInvitationEmailAsync(
            string email,
            string fullName,
            string token)
        {
            string invitationLink =
                $"{_settings.ApplicationUrl.TrimEnd('/')}/set-password?token={Uri.EscapeDataString(token)}";

            using var message = new MailMessage();

            message.From = new MailAddress(
                _settings.SenderEmail,
                _settings.SenderName);

            message.To.Add(email);

            message.Subject = "Invitation to Wauly CRP";

            message.IsBodyHtml = true;

            message.Body = $@"
        <html>
        <body style='font-family:Arial,sans-serif;color:#333'>

            <h2>Welcome to Wauly CRP!</h2>

            <p>Hello {WebUtility.HtmlEncode(fullName)},</p>

            <p>
                Your account has been created by the administrator.
            </p>

            <p>
                Please click the button below to set your password
                and activate your account.
            </p>

            <p style='margin:30px 0'>
                <a href='{WebUtility.HtmlEncode(invitationLink)}'
                   style='background-color:#2563eb;
                          color:white;
                          padding:12px 24px;
                          text-decoration:none;
                          border-radius:5px'>
                    Set Password
                </a>
            </p>

            <p>This invitation link expires in 24 hours.</p>

            <p>If you were not expecting this invitation,
               please ignore this email.</p>

            <p>Regards,<br/>Wauly CRP Team</p>

        </body>
        </html>";

            using var smtp = new SmtpClient(
                _settings.SmtpHost,
                _settings.SmtpPort)
            {
                Credentials = new NetworkCredential(
                    _settings.SmtpUsername,
                    _settings.SmtpPassword),

                EnableSsl = true
            };

            await smtp.SendMailAsync(message);
        }
    }
}
