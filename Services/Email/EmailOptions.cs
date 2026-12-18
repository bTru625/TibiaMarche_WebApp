namespace TibiaMarche_WebApp.Services.Email
{
    /// <summary>
    /// W16: settings for sending email through SMTP (Gmail). Host, Port and FromName are in appsettings.json
    /// (section "Email"). Username and Password are NEVER committed: set them with dotnet user-secrets on each
    /// machine that runs the web app:
    ///   dotnet user-secrets set "Email:Username" "the-project-account@gmail.com"
    ///   dotnet user-secrets set "Email:Password" "the 16-character Google app password"
    /// </summary>
    public class EmailOptions
    {
        public const string SectionName = "Email";

        public string Host { get; set; } = "smtp.gmail.com";
        public int Port { get; set; } = 587;

        /// <summary>The Gmail address used to sign in (user-secrets).</summary>
        public string? Username { get; set; }

        /// <summary>The Google app password (user-secrets), not the account password.</summary>
        public string? Password { get; set; }

        /// <summary>Shown as the sender's name.</summary>
        public string FromName { get; set; } = "TibiaMarché";

        /// <summary>Sender address. Leave empty to use Username (Gmail only sends from its own address).</summary>
        public string? FromAddress { get; set; }

        public bool IsConfigured => !string.IsNullOrWhiteSpace(Username) && !string.IsNullOrWhiteSpace(Password);
    }
}
