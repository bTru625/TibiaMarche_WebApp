using Microsoft.AspNetCore.Mvc;
using TibiaMarche_WebApp.Models;
using TibiaMarche_WebApp.Models.ViewModels;
using TibiaMarche_WebApp.Services.Auth;
using TibiaMarche_WebApp.Services.Data;

namespace TibiaMarche_WebApp.Controllers
{
    /// <summary>
    /// The buyer's orders:
    ///   GET  /Orders                        My orders, newest first
    ///   GET  /Orders/{id}                   one order (countdown, Cancel, payment area while waiting for payment)
    ///   POST /Orders/{id}/cancel            cancel it (only while waiting for payment)
    ///   POST /Orders/{id}/simulate-payment  TESTING ONLY, Development only (404 elsewhere), until Stripe exists
    ///
    /// Buyers only, and only their OWN orders: the uid comes from the login, and an order of someone else is
    /// answered exactly like a missing one.
    /// </summary>
    [RequireRole]
    [BlockAdmin]
    [Route("Orders")]
    public class OrdersController : Controller
    {
        private readonly OrderRepository _orderData;
        private readonly OrderService _orders;
        private readonly ICurrentUser _user;
        private readonly IWebHostEnvironment _env;
        private readonly ILogger<OrdersController> _logger;

        public OrdersController(OrderRepository orderData, OrderService orders, ICurrentUser user, IWebHostEnvironment env, ILogger<OrdersController> logger)
        {
            _orderData = orderData;
            _orders = orders;
            _user = user;
            _env = env;
            _logger = logger;
        }

        [HttpGet("")]
        public async Task<IActionResult> Index()
        {
            ViewData["Title"] = "My orders";
            var mine = new List<Order>();
            try
            {
                mine = (await _orderData.GetAllAsync())
                    .Where(o => o.BuyerId == _user.Uid)
                    .OrderByDescending(o => o.CreatedAt)
                    .Select(Order.FromRecord)
                    .ToList();
            }
            catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException or System.Text.Json.JsonException)
            {
                _logger.LogError(ex, "Loading the buyer's orders failed");
                TempData["Error"] = "Could not load your orders. Please try again in a moment.";
            }
            return View(mine);
        }

        [HttpGet("{id:int}")]
        public async Task<IActionResult> Details(int id)
        {
            OrderRecord? record = await LoadOwnAsync(id);
            if (record == null)
            {
                TempData["Error"] ??= "That order was not found.";
                return RedirectToAction(nameof(Index));
            }

            ViewData["Title"] = $"Order #{id}";
            return View(new OrderDetailsViewModel
            {
                Order = Order.FromRecord(record),
                CanSimulatePayment = _env.IsDevelopment()
            });
        }

        [HttpPost("{id:int}/cancel"), ValidateAntiForgeryToken]
        public async Task<IActionResult> Cancel(int id)
        {
            RepoResult result = await RunAsync(() => _orders.CancelAsync(id, _user.Uid!, "Cancelled by the buyer"));
            TempData[result.Ok ? "Message" : "Error"] = result.Message;
            return RedirectToAction(nameof(Details), new { id });
        }

        // TESTING ONLY until Stripe exists. STRIPE: Brett removes this action when the real payment works.
        [HttpPost("{id:int}/simulate-payment"), ValidateAntiForgeryToken]
        public async Task<IActionResult> SimulatePayment(int id)
        {
            if (!_env.IsDevelopment())
            {
                return NotFound();
            }
            if (await LoadOwnAsync(id) == null)
            {
                TempData["Error"] ??= "That order was not found.";
                return RedirectToAction(nameof(Index));
            }

            RepoResult result = await RunAsync(() => _orders.MarkPaidAsync(id, "TEST-" + DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()));
            TempData[result.Ok ? "Message" : "Error"] = result.Message;
            return RedirectToAction(nameof(Details), new { id });
        }

        /// <summary>The order if it belongs to the signed-in buyer, otherwise null.</summary>
        private async Task<OrderRecord?> LoadOwnAsync(int id)
        {
            try
            {
                OrderRecord? record = await _orderData.GetAsync(id);
                return record != null && record.BuyerId == _user.Uid ? record : null;
            }
            catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException or System.Text.Json.JsonException)
            {
                _logger.LogError(ex, "Loading order {Id} failed", id);
                TempData["Error"] = "Could not load the order. Please try again in a moment.";
                return null;
            }
        }

        private async Task<RepoResult> RunAsync(Func<Task<RepoResult>> change)
        {
            try
            {
                return await change();
            }
            catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException or System.Text.Json.JsonException)
            {
                _logger.LogError(ex, "Order change failed");
                return new RepoResult(false, "Could not reach the database. Nothing was changed.");
            }
        }
    }
}
