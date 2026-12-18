namespace TibiaMarche_WebApp.Services.Email
{
    /// <summary>W16: sends a plain-text email. See <see cref="SmtpEmailService"/>.</summary>
    public interface IEmailService
    {
        /// <summary>False until Email:Username and Email:Password are set in user-secrets.</summary>
        bool IsConfigured { get; }

        /// <summary>Sends one email. Throws when the mail server refuses it or cannot be reached.</summary>
        Task SendAsync(string toAddress, string subject, string body, CancellationToken ct = default);
    }
}
