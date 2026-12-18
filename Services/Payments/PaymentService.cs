using Microsoft.Extensions.Options;
using Stripe;
using TibiaMarche_WebApp.Models;
using TibiaMarche_WebApp.Services.Data;

namespace TibiaMarche_WebApp.Services.Payments
{
    /// <summary>What <see cref="PaymentService.CreateIntentAsync"/> found: a client secret, or an error with an HTTP status.</summary>
    public record PaymentIntentResult(bool Ok, string? ClientSecret, string? Error, int HttpStatus)
    {
        public static PaymentIntentResult Success(string clientSecret) => new(true, clientSecret, null, 200);
        public static PaymentIntentResult Fail(int httpStatus, string error) => new(false, null, error, httpStatus);
    }

    /// <summary>
    /// W19: creates the Stripe PaymentIntent for an order. Used by the website and the Android app (same endpoint).
    ///
    /// SECURITY: the amount and currency ALWAYS come from the order in Firebase (computed by OrderService at
    /// checkout), never from the browser or the phone. The order must belong to the signed-in buyer, still be
    /// PendingPayment and not be past expiresAt. Only the client secret is sent back.
    ///
    /// The order is marked paid by the webhook (StripeWebhook in PaymentsApiController), never from the page.
    /// </summary>
    public class PaymentService
    {
        // Stripe's minimum charge, in minor units (cents): MXN 10, everything else 0.50. See https://docs.stripe.com/currencies
        private static readonly Dictionary<string, long> MinimumMinorUnits = new()
        {
            ["mxn"] = 1000, ["cad"] = 50, ["usd"] = 50, ["eur"] = 50, ["brl"] = 50
        };

        private readonly StripeOptions _options;
        private readonly OrderRepository _orders;
        private readonly ILogger<PaymentService> _logger;
        private readonly StripeClient? _client;

        public PaymentService(IOptions<StripeOptions> options, OrderRepository orders, ILogger<PaymentService> logger)
        {
            _options = options.Value;
            _orders = orders;
            _logger = logger;
            if (!string.IsNullOrWhiteSpace(_options.SecretKey))
            {
                _client = new StripeClient(_options.SecretKey);
            }
        }

        public bool IsConfigured => _client != null && !string.IsNullOrWhiteSpace(_options.PublishableKey);

        public string? PublishableKey => _options.PublishableKey;

        /// <summary>The amount in Stripe's smallest unit (cents). Rounded once, as a decimal, to avoid double errors.</summary>
        public static long ToMinorUnits(double total)
        {
            return (long)Math.Round((decimal)total * 100m, MidpointRounding.AwayFromZero);
        }

        public async Task<PaymentIntentResult> CreateIntentAsync(int orderId, string buyerUid, CancellationToken ct = default)
        {
            if (!IsConfigured)
            {
                return PaymentIntentResult.Fail(503, "Payments are not set up on the server yet.");
            }

            OrderRecord? order = await _orders.GetAsync(orderId, ct);
            if (order == null || order.BuyerId != buyerUid)
            {
                return PaymentIntentResult.Fail(404, "That order was not found.");
            }
            if (order.Status != OrderStatus.PendingPayment)
            {
                return PaymentIntentResult.Fail(409, $"This order is {order.Status.DisplayName().ToLowerInvariant()}, so it cannot be paid.");
            }
            if (order.ExpiresAt <= DateTimeOffset.UtcNow.ToUnixTimeMilliseconds())
            {
                return PaymentIntentResult.Fail(409, "The payment time for this order has run out.");
            }

            long amount = ToMinorUnits(order.Total);
            string currency = order.Currency.ToLowerInvariant();
            if (MinimumMinorUnits.TryGetValue(currency, out long minimum) && amount < minimum)
            {
                return PaymentIntentResult.Fail(400, $"The total is below the minimum card payment for {order.Currency}.");
            }

            var service = _client!.V1.PaymentIntents;
            try
            {
                // Reload of the page, or the Android app asking twice: reuse the intent made for this order.
                if (!string.IsNullOrEmpty(order.PaymentIntentId))
                {
                    PaymentIntent existing = await service.GetAsync(order.PaymentIntentId, cancellationToken: ct);
                    if (IsReusable(existing, amount, currency) && !string.IsNullOrEmpty(existing.ClientSecret))
                    {
                        return PaymentIntentResult.Success(existing.ClientSecret);
                    }
                }

                var create = new PaymentIntentCreateOptions
                {
                    Amount = amount,
                    Currency = currency,
                    // Card (and whatever else is switched on in the Stripe Dashboard test mode); see https://docs.stripe.com/api/payment_intents/create
                    AutomaticPaymentMethods = new PaymentIntentAutomaticPaymentMethodsOptions { Enabled = true },
                    Description = $"TibiaMarché order #{orderId}",
                    // The webhook reads these to know which order was paid.
                    Metadata = new Dictionary<string, string>
                    {
                        ["orderId"] = orderId.ToString(),
                        ["buyerId"] = buyerUid
                    }
                };
                // The idempotency key makes two simultaneous requests for the same order share ONE intent.
                var requestOptions = new RequestOptions { IdempotencyKey = $"tm-order-{orderId}-{amount}-{currency}" };
                PaymentIntent intent = await service.CreateAsync(create, requestOptions, ct);

                await _orders.UpdateAsync(orderId, o =>
                {
                    o.PaymentIntentId = intent.Id;
                    return null;
                }, "Payment intent saved.", ct);

                return PaymentIntentResult.Success(intent.ClientSecret);
            }
            catch (StripeException ex)
            {
                _logger.LogError(ex, "Stripe refused or could not be reached for order {OrderId}", orderId);
                return PaymentIntentResult.Fail(502, "The payment service could not be reached. Please try again.");
            }
        }

        /// <summary>
        /// Cancels the order's PaymentIntent (called when the order is cancelled or expires) so it can no longer be paid.
        /// Never throws: if Stripe cannot be reached, or the intent is already paid, it is only logged. A payment that
        /// still gets through lands on a Cancelled order, which MarkPaidAsync turns into "Needs refund".
        /// </summary>
        public async Task CancelIntentAsync(string? paymentIntentId, CancellationToken ct = default)
        {
            if (_client == null || string.IsNullOrEmpty(paymentIntentId))
            {
                return;
            }
            try
            {
                await _client.V1.PaymentIntents.CancelAsync(paymentIntentId, cancellationToken: ct);
            }
            catch (StripeException ex)
            {
                _logger.LogWarning(ex, "Could not cancel Stripe PaymentIntent {PaymentIntentId} (it may already be paid or cancelled)", paymentIntentId);
            }
        }

        private static bool IsReusable(PaymentIntent intent, long amount, string currency)
        {
            bool open = intent.Status is "requires_payment_method" or "requires_confirmation" or "requires_action";
            return open && intent.Amount == amount && string.Equals(intent.Currency, currency, StringComparison.OrdinalIgnoreCase);
        }
    }
}
