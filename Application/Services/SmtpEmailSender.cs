using System.Net;
using System.Net.Mail;
using Application.Interfaces;
using Microsoft.Extensions.Configuration;

namespace Application.Services
{
    /// <summary>
    /// Sends mail through the SMTP server in configuration. Set the values as environment variables
    /// (Smtp__Host, Smtp__Port, Smtp__User, Smtp__Password, Smtp__From, Smtp__EnableSsl), not in appsettings.
    /// </summary>
    public sealed class SmtpEmailSender : IEmailSender
    {
        private readonly IConfiguration _configuration;

        public SmtpEmailSender(IConfiguration configuration) => _configuration = configuration;

        public bool IsConfigured =>
            !string.IsNullOrWhiteSpace(_configuration["Smtp:Host"])
            && !string.IsNullOrWhiteSpace(_configuration["Smtp:From"]);

        public async Task SendAsync(string to, string subject, string htmlBody)
        {
            using var client = new SmtpClient(_configuration["Smtp:Host"], _configuration.GetValue("Smtp:Port", 587))
            {
                EnableSsl = _configuration.GetValue("Smtp:EnableSsl", true),
                Timeout = 15_000
            };
            var user = _configuration["Smtp:User"];
            if (!string.IsNullOrWhiteSpace(user))
                client.Credentials = new NetworkCredential(user, _configuration["Smtp:Password"]);

            using var message = new MailMessage(
                new MailAddress(_configuration["Smtp:From"]!, "GO Delivery"),
                new MailAddress(to))
            {
                Subject = subject,
                Body = htmlBody,
                IsBodyHtml = true
            };
            await client.SendMailAsync(message);
        }
    }
}
