using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TibiaMarche_WebApp.Models;
using TibiaMarche_WebApp.Services.Auth;
using TibiaMarche_WebApp.Services.Data;

namespace TibiaMarche_WebApp.Controllers.Api
{
    /// <summary>
    /// Orders API for the Android app. It sends the user's Firebase ID token ("Authorization: Bearer ...") like
    /// ItemsApiController; the website's login cookie works too. Without a login: 401; wrong role: 403.
    ///
    ///   POST /api/orders/checkout              buyers   body { "itemKeys": [3, 7], "characters": { "Antica": "Bubble" }, "currency": "USD" }
    ///   POST /api/orders/{id}/cancel           the buyer who owns the order
    ///   POST /api/orders/{id}/deliver          admins
    ///   POST /api/orders/{id}/simulate-payment ONLY in Development (404 everywhere else), the buyer who owns it
    ///
    /// SECURITY: the uid and email always come from the token (ICurrentUser), never from the body.
    /// Errors come back as { "error": "...", "unavailableItems": [...], "characterErrors": { server: message } }.
    /// </summary>
    [ApiController]
    [Route("api/orders")]
    [Authorize]
    public class OrdersApiController : ControllerBase
    {
        private readonly OrderService _orders;
        private readonly OrderRepository _orderData;
        private readonly ICurrentUser _user;
        private readonly IWebHostEnvironment _env;
        private readonly ILogger<OrdersApiController> _logger;

        public OrdersApiController(OrderService orders, OrderRepository orderData, ICurrentUser user, IWebHostEnvironment env, ILogger<OrdersApiController> logger)
        {
            _orders = orders;
            _orderData = orderData;
            _user = user;
            _env = env;
            _logger = logger;
        }

        /// <summary>The JSON body of POST /api/orders/checkout. Prices are NOT part of it: the server reads them.</summary>
        public class CheckoutRequest
        {
            public List<int> ItemKeys { get; set; } = new();
            public Dictionary<string, string> Characters { get; set; } = new();
            public string? Currency { get; set; }
        }

        [HttpPost("checkout")]
        [Authorize(Roles = Roles.Buyer)]
        public async Task<IActionResult> Checkout([FromBody] CheckoutRequest body, CancellationToken ct)
        {
            if (string.IsNullOrEmpty(_user.Uid))
            {
                return Unauthorized();
            }
            if (!Enum.TryParse(body.Currency ?? "CAD", ignoreCase: true, out Currency currency) || !Enum.IsDefined(currency))
            {
                return BadRequest(new { error = "Unknown currency." });
            }

            CheckoutResult result;
            try
            {
                result = await _orders.CheckoutAsync(_user.Uid, _user.Email ?? string.Empty, body.ItemKeys, body.Characters, currency, ct);
            }
            catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException or System.Text.Json.JsonException)
            {
                _logger.LogError(ex, "API checkout failed");
                return StatusCode(StatusCodes.Status502BadGateway, new { error = "The database could not be reached. Nothing was reserved." });
            }

            if (result.Ok)
            {
                return Ok(result.Order);
            }
            var error = new { error = result.Error, unavailableItems = result.UnavailableItems, characterErrors = result.CharacterErrors };
            return result.Problem == CheckoutProblem.Conflict ? Conflict(error) : BadRequest(error);
        }

        [HttpPost("{id:int}/cancel")]
        [Authorize(Roles = Roles.Buyer)]
        public async Task<IActionResult> Cancel(int id, CancellationToken ct)
        {
            // CancelAsync itself checks that this buyer owns the order.
            return await RunAsync(() => _orders.CancelAsync(id, _user.Uid!, "Cancelled by the buyer", ct), id, ct);
        }

        [HttpPost("{id:int}/deliver")]
        [Authorize(Roles = Roles.Admin)]
        public async Task<IActionResult> Deliver(int id, CancellationToken ct)
        {
            return await RunAsync(() => _orders.MarkDeliveredAsync(id, _user.Uid!, ct), id, ct);
        }

        /// <summary>
        /// TESTING ONLY, until Stripe exists: pretends the payment went through. Answers 404 outside Development,
        /// so it can never be used on the real site.
        /// </summary>
        [HttpPost("{id:int}/simulate-payment")]
        [Authorize(Roles = Roles.Buyer)]
        public async Task<IActionResult> SimulatePayment(int id, CancellationToken ct)
        {
            if (!_env.IsDevelopment())
            {
                return NotFound();
            }
            OrderRecord? order = await _orderData.GetAsync(id, ct);
            if (order == null || order.BuyerId != _user.Uid)
            {
                return NotFound(new { error = "That order was not found." });
            }
            return await RunAsync(() => _orders.MarkPaidAsync(id, "TEST-" + DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), ct), id, ct);
        }

        /// <summary>Runs an order change and answers 200 with the order, or 400/404 with the message.</summary>
        private async Task<IActionResult> RunAsync(Func<Task<RepoResult>> change, int id, CancellationToken ct)
        {
            if (string.IsNullOrEmpty(_user.Uid))
            {
                return Unauthorized();
            }
            try
            {
                RepoResult result = await change();
                if (!result.Ok)
                {
                    return result.Message == "That order was not found."
                        ? NotFound(new { error = result.Message })
                        : BadRequest(new { error = result.Message });
                }
                return Ok(new { message = result.Message, order = await _orderData.GetAsync(id, ct) });
            }
            catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException or System.Text.Json.JsonException)
            {
                _logger.LogError(ex, "API change on order {Id} failed", id);
                return StatusCode(StatusCodes.Status502BadGateway, new { error = "The database could not be reached." });
            }
        }
    }
}
