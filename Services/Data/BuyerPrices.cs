using TibiaMarche_WebApp.Models;
using TibiaMarche_WebApp.Services.Auth;
using TibiaMarche_WebApp.Services.ExchangeRates;

namespace TibiaMarche_WebApp.Services.Data
{
    // Prices are stored in CAD; this shows them in the buyer's currency (users/{uid}/currency) as "12.34 USD".
    // Scoped, so the currency is only read once per request.
    public class BuyerPrices
    {
        private readonly ICurrentUser _user;
        private readonly IUserProfileService _profiles;
        private readonly ExchangeRateService _rates;
        private readonly ILogger<BuyerPrices> _logger;

        private Currency? _currency;

        public BuyerPrices(ICurrentUser user, IUserProfileService profiles, ExchangeRateService rates, ILogger<BuyerPrices> logger)
        {
            _user = user;
            _profiles = profiles;
            _rates = rates;
            _logger = logger;
        }

        // Falls back to CAD for visitors, the admin, read errors, or when the rates aren't loaded yet (same as Account page).
        public async Task<Currency> GetCurrencyAsync()
        {
            if (_currency != null)
            {
                return _currency.Value;
            }

            Currency currency = Currency.CAD;
            if (_user.IsAuthenticated && !_user.IsAdmin && !string.IsNullOrEmpty(_user.Uid))
            {
                try
                {
                    currency = await _profiles.GetCurrencyAsync(_user.Uid);
                }
                catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException or System.Text.Json.JsonException)
                {
                    _logger.LogWarning(ex, "Could not read the buyer's currency; showing CAD");
                }
            }
            if (!_rates.IsReady || !currency.HasRate())
            {
                currency = Currency.CAD;
            }

            _currency = currency;
            return currency;
        }

        public string Format(double amountCad, Currency currency)
        {
            double amount = _rates.Convert(amountCad, Currency.CAD, currency);
            return $"{amount:0.00} {currency}";
        }

        // Same amount as Format but as a number, for the store's min/max price filter.
        // Goes through the same "0.00" text so it always matches the price shown on the card.
        public double Amount(double amountCad, Currency currency)
        {
            double amount = _rates.Convert(amountCad, Currency.CAD, currency);
            string text = amount.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
            return double.Parse(text, System.Globalization.CultureInfo.InvariantCulture);
        }
    }
}
