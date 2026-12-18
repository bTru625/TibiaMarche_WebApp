using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Options;
using MimeKit;

namespace TibiaMarche_WebApp.Services.Email
{
    /// <summary>
    /// W16: sends email through SMTP (Gmail by default) with MailKit, connecting with STARTTLS on port 587.
    /// A new connection is opened for each email; the app sends very few, so there is no pooling.
    /// </summary>
    public class SmtpEmailService : IEmailService
    {
        private readonly EmailOptions _options;

        public SmtpEmailService(IOptions<EmailOptions> options)
        {
            _options = options.Value;
        }

        public bool IsConfigured => _options.IsConfigured;

        public async Task SendAsync(string toAddress, string subject, string body, CancellationToken ct = default)
        {
            if (!IsConfigured)
            {
                throw new InvalidOperationException("Email is not configured (set Email:Username and Email:Password with dotnet user-secrets).");
            }

            var message = new MimeMessage();
            message.From.Add(new MailboxAddress(_options.FromName, string.IsNullOrWhiteSpace(_options.FromAddress) ? _options.Username : _options.FromAddress));
            message.To.Add(MailboxAddress.Parse(toAddress));
            message.Subject = subject;
            message.Body = new TextPart("plain") { Text = body };

            using var client = new SmtpClient();
            await client.ConnectAsync(_options.Host, _options.Port, SecureSocketOptions.StartTls, ct);
            await client.AuthenticateAsync(_options.Username, _options.Password, ct);
            await client.SendAsync(message, ct);
            await client.DisconnectAsync(true, ct);
        }
    }
}
