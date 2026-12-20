using Microsoft.AspNetCore.Mvc;
using TibiaMarche_WebApp.Models;
using TibiaMarche_WebApp.Models.ViewModels;
using TibiaMarche_WebApp.Services.Auth;
using TibiaMarche_WebApp.Services.Data;

namespace TibiaMarche_WebApp.Controllers
{
    /// <summary>
    /// The buyer's cart (/Cart), shared with the Android app through users/{uid}/cart/{itemId} = true.
    ///
    /// Buyers only: [RequireRole] sends visitors to Login (and back here), [BlockAdmin] sends the admin to
    /// the admin pages. The uid always comes from the signed-in user inside CartService, never from the
    /// form or the URL; the forms only send the item id.
    ///
    /// The Checkout button opens /Checkout (CheckoutController).
    /// </summary>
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

            // Reading the cart also removes items that are gone or no longer Available
            // (the layout shows a message for each one).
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
            // Add up in CAD (how prices are stored), then convert once.
            model.Total = _prices.Format(cart.Items.Sum(i => i.Price), currency);
            return View(model);
        }

        // "Add to cart" on the store page. Saves users/{uid}/cart/{id} = true.
        // The item's status is NOT changed (it stays Available), same as Android.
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
                    // The store plays a random spell effect over this item's card (wwwroot/js/effects.js).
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

        // The trash button on the cart page. Deletes users/{uid}/cart/{id}.
        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Remove(int id)
        {
            try
            {
                // The name is only for the message; the item may already be gone from Firebase.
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
