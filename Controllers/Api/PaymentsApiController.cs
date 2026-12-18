using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Stripe;
using TibiaMarche_WebApp.Models;
using TibiaMarche_WebApp.Services.Data;
using TibiaMarche_WebApp.Services.Auth;
using TibiaMarche_WebApp.Services.Payments;

namespace TibiaMarche_WebApp.Controllers.Api
{
    /// <summary>
    /// W19: Stripe payments for the website AND the Android app.
    ///
    ///   POST /api/orders/{id}/payment-intent   buyers (login cookie or Firebase ID token)
    ///        -> { clientSecret, publishableKey }. Android shows PaymentSheet with it, the website the Payment Element.
    ///   POST /api/stripe/webhook               called by Stripe only. Anonymous, but the Stripe-Signature header is
    ///        checked with the webhook secret; without a valid signature the answer is 400 and nothing happens.
    ///
    /// Nothing is marked paid from a page or a phone: only the webhook (payment_intent.succeeded) calls
    /// OrderService.MarkPaidAsync.
    /// </summary>
    [ApiController]
    [Route("api")]
    public class PaymentsApiController : ControllerBase
    {
        private readonly PaymentService _payments;
        private readonly OrderService _orders;
        private readonly OrderRepository _orderData;
        private readonly StripeOptions _options;
        private readonly ICurrentUser _user;
        private readonly ILogger<PaymentsApiController> _logger;

        public PaymentsApiController(PaymentService payments, OrderService orders, OrderRepository orderData,
            IOptions<StripeOptions> options, ICurrentUser user, ILogger<PaymentsApiController> logger)
        {
            _payments = payments;
            _orders = orders;
            _orderData = orderData;
            _options = options.Value;
            _user = user;
            _logger = logger;
        }

        [HttpPost("orders/{id:int}/payment-intent")]
        [Authorize(Roles = Roles.Buyer)]
        public async Task<IActionResult> CreatePaymentIntent(int id, CancellationToken ct)
        {
            if (string.IsNullOrEmpty(_user.Uid))
            {
                return Unauthorized();
            }

            PaymentIntentResult result;
            try
            {
                result = await _payments.CreateIntentAsync(id, _user.Uid, ct);
            }
            catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException or System.Text.Json.JsonException)
            {
                _logger.LogError(ex, "Creating the payment intent for order {Id} failed", id);
                return StatusCode(StatusCodes.Status502BadGateway, new { error = "The database could not be reached." });
            }

            if (!result.Ok)
            {
                return StatusCode(result.HttpStatus, new { error = result.Error });
            }
            return Ok(new { clientSecret = result.ClientSecret, publishableKey = _payments.PublishableKey });
        }

        [HttpPost("stripe/webhook")]
        [AllowAnonymous]
        public async Task<IActionResult> StripeWebhook(CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(_options.WebhookSecret))
            {
                _logger.LogError("Stripe webhook called but Stripe:WebhookSecret is not set.");
                return StatusCode(StatusCodes.Status503ServiceUnavailable);
            }

            string json = await new StreamReader(Request.Body).ReadToEndAsync(ct);
            Event stripeEvent;
            try
            {
                // throwOnApiVersionMismatch: false, because the CLI/dashboard may use a newer API version than the SDK.
                stripeEvent = EventUtility.ConstructEvent(json, Request.Headers["Stripe-Signature"], _options.WebhookSecret,
                    throwOnApiVersionMismatch: false);
            }
            catch (StripeException ex)
            {
                _logger.LogWarning("Stripe webhook rejected (bad signature): {Message}", ex.Message);
                return BadRequest();
            }

            if (stripeEvent.Type != "payment_intent.succeeded" || stripeEvent.Data.Object is not PaymentIntent intent)
            {
                return Ok();   // other events are not needed
            }

            try
            {
                await HandleSucceededAsync(intent, ct);
                return Ok();
            }
            catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException or System.Text.Json.JsonException)
            {
                // The database was unreachable: 500 makes Stripe try again later.
                _logger.LogError(ex, "Handling payment {PaymentId} failed; Stripe will retry", intent.Id);
                return StatusCode(StatusCodes.Status500InternalServerError);
            }
        }

        private async Task HandleSucceededAsync(PaymentIntent intent, CancellationToken ct)
        {
            if (!intent.Metadata.TryGetValue("orderId", out string? orderIdText) || !int.TryParse(orderIdText, out int orderId))
            {
                _logger.LogWarning("Payment {PaymentId} has no orderId in its metadata; ignored.", intent.Id);
                return;
            }

            OrderRecord? order = await _orderData.GetAsync(orderId, ct);
            if (order == null)
            {
                _logger.LogError("PAYMENT PROBLEM: payment {PaymentId} is for order {OrderId}, which does not exist. Refund it in Stripe.", intent.Id, orderId);
                return;
            }

            // Belt and braces: what Stripe collected must be exactly what the order says.
            long expected = PaymentService.ToMinorUnits(order.Total);
            if (intent.AmountReceived != expected || !string.Equals(intent.Currency, order.Currency, StringComparison.OrdinalIgnoreCase))
            {
                _logger.LogError("PAYMENT PROBLEM: payment {PaymentId} collected {Got} {Cur} but order {OrderId} is {Expected} {OrderCur}. Not marked paid; check it in Stripe.",
                    intent.Id, intent.AmountReceived, intent.Currency, orderId, expected, order.Currency);
                return;
            }

            // MarkPaidAsync is safe to call twice and puts late or odd payments into PaymentProblem ("Needs refund").
            RepoResult result = await _orders.MarkPaidAsync(orderId, intent.Id, ct);
            _logger.LogInformation("Stripe payment {PaymentId} for order {OrderId}: {Message}", intent.Id, orderId, result.Message);
        }
    }
}
