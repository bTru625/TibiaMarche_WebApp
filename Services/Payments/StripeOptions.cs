namespace TibiaMarche_WebApp.Services.Payments
{
    /// <summary>
    /// Stripe settings. NOTHING here goes in appsettings.json or git: set all three with dotnet user-secrets
    /// ("Stripe:SecretKey", "Stripe:PublishableKey", "Stripe:WebhookSecret"). Use TEST keys (sk_test_..., pk_test_...).
    /// The webhook secret (whsec_...) is the one "stripe listen" prints.
    /// </summary>
    public class StripeOptions
    {
        public const string SectionName = "Stripe";

        public string? SecretKey { get; set; }
        public string? PublishableKey { get; set; }
        public string? WebhookSecret { get; set; }
    }
}
