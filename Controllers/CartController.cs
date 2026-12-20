using Microsoft.AspNetCore.Mvc;
using TibiaMarche_WebApp.Models;
using TibiaMarche_WebApp.Models.ViewModels;
using TibiaMarche_WebApp.Services.Auth;
using TibiaMarche_WebApp.Services.Data;

namespace TibiaMarche_WebApp.Controllers
{
    // Cart page, same cart as Android (users/{uid}/cart). Buyers only, the forms just send the item id.
    [RequireRole]
    [BlockAdmin]
    public class CartController : Controller
    {
        private readonly CartService _cart;
        private readonly ItemRepository _items;
        private readonly BuyerPrices _prices;
        private readonly ILogger<CartController> _logger;

        public CartController(CartService cart, ItemRepository items, BuyerPrices prices, ILogger<CartController> logger)
        {
            _cart = cart;
            _items = items;
            _prices = prices;
            _logger = logger;
        }

        [HttpGet]
        public async Task<IActionResult> Index()
        {
            ViewData["Title"] = "Cart";

            var model = new CartViewModel { DatabaseConfigured = _items.IsConfigured };
            if (!model.DatabaseConfigured)
            {
                return View(model);
            }

            // This also removes sold/deleted items, the layout shows a message for each.
            CartContents cart = await _cart.GetCartAsync();
            Currency currency = await _prices.GetCurrencyAsync();

            model.Failed = cart.Failed;
            model.Items = cart.Items
                .OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase)
                .Select(i => new StoreItemViewModel
                {
                    Id = i.Id,
                    Name = i.Name,
                    ImageUrl = ItemImages.Url(i.Img),
                    Server = ServerList.DisplayName(i.Server),
                    Price = _prices.Format(i.Price, currency),
                    InCart = true
                })
                .ToList();
            // Sum in CAD and convert once.
            model.Total = _prices.Format(cart.Items.Sum(i => i.Price), currency);
            return View(model);
        }

        // Item stays Available, same as Android.
        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Add(int id)
        {
            try
            {
                ItemRecord? item = await _items.GetAsync(id);
                if (item == null || item.Status != Status.Available)
                {
                    TempData["Error"] = "That item is no longer available.";
                }
                else if (await _cart.ContainsAsync(id))
                {
                    TempData["Error"] = $"{item.Name} is already in your cart.";
                }
                else
                {
                    await _cart.AddAsync(id);
                    TempData["Message"] = $"{item.Name} added to your cart";
                    // Tells the store page to play an effect on this card (effects.js).
                    TempData["CartEffect"] = "add";
                    TempData["CartEffectItem"] = id;
                }
            }
            catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException or System.Text.Json.JsonException)
            {
                _logger.LogError(ex, "Adding item {Id} to the cart failed", id);
                TempData["Error"] = "Could not add the item to your cart. Please try again in a moment.";
            }
            return RedirectToAction("Index", "Home");
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Remove(int id)
        {
            try
            {
                // Only for the message, the item might already be deleted.
                ItemRecord? item = await _items.GetAsync(id);
                await _cart.RemoveAsync(id);
                TempData["Message"] = $"{item?.Name ?? "The item"} removed from your cart";
            }
            catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException or System.Text.Json.JsonException)
            {
                _logger.LogError(ex, "Removing item {Id} from the cart failed", id);
                TempData["Error"] = "Could not remove the item from your cart. Please try again in a moment.";
            }
            return RedirectToAction(nameof(Index));
        }
    }
}
