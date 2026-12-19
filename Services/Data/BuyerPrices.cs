using TibiaMarche_WebApp.Models;
using TibiaMarche_WebApp.Services.Auth;
using TibiaMarche_WebApp.Services.ExchangeRates;

namespace TibiaMarche_WebApp.Services.Data
{
    /// <summary>
    /// Shows item prices (stored in CAD) in the buyer's own currency (users/{uid}/currency), converted with
    /// Brett's ExchangeRateService. Visitors always see CAD. Same format as the Account page: "12.34 USD".
    ///
    /// Registered as SCOPED (one per web request), so the buyer's currency is read once per request.
    /// </summary>
    public class BuyerPrices
    {
        private readonly ICurrentUser _user;
        private readonly IUserProfileService _profiles;
        private readonly ExchangeRateService _rates;
        private readonly ILogger<BuyerPrices> _logger;

        private Currency? _currency;   // read once per request

        public BuyerPrices(ICurrentUser user, IUserProfileService profiles, ExchangeRateService rates, ILogger<BuyerPrices> logger)
        {
            _user = user;
            _profiles = profiles;
            _rates = rates;
            _logger = logger;
        }

        /// <summary>
        /// The currency to show prices in: the buyer's saved currency, or CAD for visitors, for the admin,
        /// when it can't be read, or while the exchange rates are not loaded yet (same rule as the Account page).
        /// </summary>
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

        /// <summary>"12.34 USD": a CAD amount converted to <paramref name="currency"/>.</summary>
        public string Format(double amountCad, Currency currency)
        {
            double amount = _rates.Convert(amountCad, Currency.CAD, currency);
            return $"{amount:0.00} {currency}";
        }

        /// <summary>
        /// The same converted amount as <see cref="Format"/>, as a number rounded to 2 decimals
        /// (the store filters compare it with the Min/Max price boxes).
        /// </summary>
        public double Amount(double amountCad, Currency currency)
        {
            // Rounded with the same "0.00" format as Format, so the number always equals the price text.
            double amount = _rates.Convert(amountCad, Currency.CAD, currency);
            string text = amount.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
            return double.Parse(text, System.Globalization.CultureInfo.InvariantCulture);
        }
    }
}
