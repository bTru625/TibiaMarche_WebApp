using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TibiaMarche_WebApp.Models;
using TibiaMarche_WebApp.Services.Auth;
using TibiaMarche_WebApp.Services.Data;

namespace TibiaMarche_WebApp.Controllers.Api
{
    // Orders API for Android (Firebase token, the cookie works too).
    //   POST /api/orders/checkout       { "itemKeys": [3, 7], "characters": { "Antica": "Bubble" }, "currency": "USD" }
    //   POST /api/orders/{id}/cancel
    //   POST /api/orders/{id}/deliver   admin
    // uid/email come from the token, not the body. Errors: { "error", "unavailableItems", "characterErrors" }.
    [ApiController]
    [Route("api/orders")]
    [Authorize]
    public class OrdersApiController : ControllerBase
    {
        private readonly OrderService _orders;
        private readonly OrderRepository _orderData;
        private readonly ICurrentUser _user;
        private readonly ILogger<OrdersApiController> _logger;

        public OrdersApiController(OrderService orders, OrderRepository orderData, ICurrentUser user, ILogger<OrdersApiController> logger)
        {
            _orders = orders;
            _orderData = orderData;
            _user = user;
            _logger = logger;
        }

        // No prices in here on purpose, we read them from the database.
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
            // CancelAsync checks the owner.
            return await RunAsync(() => _orders.CancelAsync(id, _user.Uid!, "Cancelled by the buyer", ct), id, ct);
        }

        [HttpPost("{id:int}/deliver")]
        [Authorize(Roles = Roles.Admin)]
        public async Task<IActionResult> Deliver(int id, CancellationToken ct)
        {
            return await RunAsync(() => _orders.MarkDeliveredAsync(id, _user.Uid!, ct), id, ct);
        }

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
