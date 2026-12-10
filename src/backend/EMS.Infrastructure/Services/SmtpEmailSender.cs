using System;
using System.Net;
using System.Net.Mail;
using System.Threading;
using System.Threading.Tasks;
using EMS.Application.Interfaces.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace EMS.Infrastructure.Services
{
    public class SmtpEmailSender : IEmailSender
    {
        private readonly IConfiguration _configuration;
        private readonly ILogger<SmtpEmailSender> _logger;

        public SmtpEmailSender(IConfiguration configuration, ILogger<SmtpEmailSender> logger)
        {
            _configuration = configuration;
            _logger = logger;
        }

        public async Task SendAsync(
            string toEmail,
            string subject,
            string body,
            CancellationToken cancellationToken = default)
        {
            var smtpHost = _configuration["Email:SmtpHost"];
            if (string.IsNullOrWhiteSpace(smtpHost))
            {
                _logger.LogInformation(
                    "Email delivery skipped (Email:SmtpHost not configured). To={ToEmail} Subject={Subject}",
                    toEmail,
                    subject);
                return;
            }

            var port = int.TryParse(_configuration["Email:SmtpPort"], out var parsedPort) && parsedPort > 0
                ? parsedPort
                : 587;
            var useSsl = !bool.TryParse(_configuration["Email:UseSsl"], out var parsedSsl) || parsedSsl;
            var username = _configuration["Email:Username"];
            var password = _configuration["Email:Password"];
            var fromAddress = _configuration["Email:FromAddress"] ?? "no-reply@workforcehub.local";

            using var message = new MailMessage(fromAddress, toEmail, subject, body);
            using var client = new SmtpClient(smtpHost, port)
            {
                EnableSsl = useSsl
            };

            if (!string.IsNullOrWhiteSpace(username))
            {
                client.Credentials = new NetworkCredential(username, password);
            }

            await client.SendMailAsync(message, cancellationToken);
        }
    }
}
