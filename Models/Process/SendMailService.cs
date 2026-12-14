using MailKit;
using MailKit.Security;
using Microsoft.AspNetCore.Identity.UI.Services;
using Microsoft.Extensions.Options;
using MimeKit;

namespace DemoMVC.Models.Process
{
    public class SendMailService : IEmailSender
    {
        private readonly MailSettings _mailSettings;
        private readonly ILogger<SendMailService> _logger;

        public SendMailService(IOptions<MailSettings> mailSettings, ILogger<SendMailService> logger)
        {
            _mailSettings = mailSettings.Value;
            _logger = logger;
        }

        public async Task SendEmailAsync(string email, string subject, string htmlMessage)
        {
            var message = new MimeMessage();
            var senderMail = string.IsNullOrWhiteSpace(_mailSettings.Mail)
                ? "noreply@demomvc.local"
                : _mailSettings.Mail;
            var displayName = string.IsNullOrWhiteSpace(_mailSettings.DisplayName)
                ? "DemoMVC"
                : _mailSettings.DisplayName;

            message.Sender = new MailboxAddress(displayName, senderMail);
            message.From.Add(new MailboxAddress(displayName, senderMail));
            message.To.Add(MailboxAddress.Parse(email));
            message.Subject = subject;

            var builder = new BodyBuilder
            {
                HtmlBody = htmlMessage
            };
            message.Body = builder.ToMessageBody();

            using var smtp = new MailKit.Net.Smtp.SmtpClient();

            try
            {
                if (string.IsNullOrWhiteSpace(_mailSettings.Mail) ||
                    string.IsNullOrWhiteSpace(_mailSettings.Password) ||
                    _mailSettings.Mail.Contains("your-email", StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException("Chưa cấu hình tài khoản/App Password Gmail thật trong MailSettings.");
                }

                await smtp.ConnectAsync(_mailSettings.Host, _mailSettings.Port, SecureSocketOptions.StartTls);
                await smtp.AuthenticateAsync(_mailSettings.Mail, _mailSettings.Password);
                await smtp.SendAsync(message);
                _logger.LogInformation("Đã gửi email thành công tới {Email}", email);
            }
            catch (Exception ex)
            {
                // Nếu gửi mail thất bại -> tự động tạo thư mục mailsSave và lưu file .eml để kiểm tra
                Directory.CreateDirectory("mailsSave");
                var emailsavefile = Path.Combine("mailsSave", $"{Guid.NewGuid()}.eml");
                await message.WriteToAsync(emailsavefile);

                _logger.LogWarning(
                    ex,
                    "Gửi mail qua SMTP không thành công, đã lưu nội dung email dự phòng tại: {EmlFile}",
                    emailsavefile);
            }
            finally
            {
                if (smtp.IsConnected)
                {
                    await smtp.DisconnectAsync(true);
                }
            }
        }
    }
}
