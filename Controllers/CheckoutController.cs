using Microsoft.AspNetCore.Mvc;
using TibiaMarche_WebApp.Models;
using TibiaMarche_WebApp.Models.ViewModels;
using TibiaMarche_WebApp.Services.Auth;
using TibiaMarche_WebApp.Services.Data;

namespace TibiaMarche_WebApp.Controllers
{
    /// <summary>
    /// Checkout (/Checkout): the cart grouped by server, one "Character name on {server}" box per server, the total,
    /// and "Place order", which reserves the items and creates an order waiting for payment (OrderService.CheckoutAsync).
    ///
    /// Buyers only. SECURITY: the items come from the buyer's cart in Firebase (read here, on the server) and the uid
    /// from the login; the form only sends the character names. Prices are worked out by OrderService.
    /// </summary>
    [RequireRole]
    [BlockAdmin]
    public class CheckoutController : Controller
    {
        private readonly CartService _cart;
        private readonly BuyerPrices _prices;
        private readonly OrderService _orders;
        private readonly ICurrentUser _user;
        private readonly ILogger<CheckoutController> _logger;

        public CheckoutController(CartService cart, BuyerPrices prices, OrderService orders, ICurrentUser user, ILogger<CheckoutController> logger)
        {
            _cart = cart;
            _prices = prices;
            _orders = orders;
            _user = user;
            _logger = logger;
        }

        [HttpGet]
        public async Task<IActionResult> Index()
        {
            ViewData["Title"] = "Checkout";

            CartContents cart = await _cart.GetCartAsync();
            if (cart.Failed || cart.Items.Count == 0)
            {
                TempData["Error"] = cart.Failed ? "Could not load your cart. Please try again in a moment." : "Your cart is empty.";
                return RedirectToAction("Index", "Cart");
            }
            return View(await BuildModelAsync(cart, new CheckoutInput(), new Dictionary<string, string>()));
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Index(CheckoutInput input)
        {
            ViewData["Title"] = "Checkout";

            CartContents cart = await _cart.GetCartAsync();
            if (cart.Failed || cart.Items.Count == 0)
            {
                TempData["Error"] = cart.Failed ? "Could not load your cart. Please try again in a moment." : "Your cart is empty.";
                return RedirectToAction("Index", "Cart");
            }

            Currency currency = await _prices.GetCurrencyAsync();
            CheckoutResult result;
            try
            {
                result = await _orders.CheckoutAsync(
                    _user.Uid!, _user.Email ?? string.Empty,
                    cart.Items.Select(i => i.Id),
                    input.Characters, currency);
            }
            catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException or System.Text.Json.JsonException)
            {
                _logger.LogError(ex, "Checkout failed");
                TempData["Error"] = "Could not reach the database. Nothing was reserved. Please try again.";
                return RedirectToAction(nameof(Index));
            }

            if (result.Ok)
            {
                return RedirectToAction("Details", "Orders", new { id = result.Order!.OrderId });
            }

            if (result.UnavailableItems.Count > 0)
            {
                // Those items were taken out of the cart: show the page again with what is left.
                TempData["Error"] = result.Error;
                return RedirectToAction(nameof(Index));
            }

            // Character (or currency) problems: same page, with each message next to its box.
            if (result.CharacterErrors.Count == 0)
            {
                ModelState.AddModelError(string.Empty, result.Error ?? "Could not place the order.");
            }
            return View(await BuildModelAsync(cart, input, result.CharacterErrors));
        }

        private async Task<CheckoutViewModel> BuildModelAsync(CartContents cart, CheckoutInput input, Dictionary<string, string> errors)
        {
            Currency currency = await _prices.GetCurrencyAsync();
            return new CheckoutViewModel
            {
                MinutesToPay = (int)OrderService.PaymentTime.TotalMinutes,
                // Add up in CAD (how prices are stored), then convert once; OrderService does the same.
                Total = _prices.Format(cart.Items.Sum(i => i.Price), currency),
                Groups = cart.Items
                    .GroupBy(i => i.Server, StringComparer.OrdinalIgnoreCase)
                    .OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
                    .Select(g => new CheckoutServerGroup
                    {
                        Server = g.Key,
                        DisplayName = ServerList.DisplayName(g.Key),
                        Character = input.Characters.GetValueOrDefault(g.Key) ?? string.Empty,
                        Error = errors.FirstOrDefault(e => string.Equals(e.Key, g.Key, StringComparison.OrdinalIgnoreCase)).Value,
                        Items = g.OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase)
                            .Select(i => new StoreItemViewModel
                            {
                                Id = i.Id,
                                Name = i.Name,
                                ImageUrl = ItemImages.Url(i.Img),
                                Server = g.Key,
                                Price = _prices.Format(i.Price, currency),
                                InCart = true
                            })
                            .ToList()
                    })
                    .ToList()
            };
        }
    }
}
