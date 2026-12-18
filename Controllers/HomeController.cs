using System.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using TibiaMarche_WebApp.Models;
using TibiaMarche_WebApp.Models.ViewModels;
using TibiaMarche_WebApp.Services.Auth;
using TibiaMarche_WebApp.Services.Data;

namespace TibiaMarche_WebApp.Controllers;

public class HomeController : Controller
{
    private readonly ItemRepository _items;
    private readonly CartService _cart;
    private readonly BuyerPrices _prices;
    private readonly ICurrentUser _user;
    private readonly ILogger<HomeController> _logger;

    public HomeController(ItemRepository items, CartService cart, BuyerPrices prices, ICurrentUser user, ILogger<HomeController> logger)
    {
        _items = items;
        _cart = cart;
        _prices = prices;
        _user = user;
        _logger = logger;
    }

    // Home is the store (guests and buyers): every Available item from Firebase, one card each.
    // Visitors see prices in CAD; a signed-in buyer sees them in their own currency.
    // Admins are sent to All Items (/Admin). Privacy and Error stay open to everyone.
    [BlockAdmin]
    public async Task<IActionResult> Index()
    {
        ViewData["Title"] = "Store";

        var model = new StoreViewModel
        {
            DatabaseConfigured = _items.IsConfigured,
            IsBuyer = _user.IsAuthenticated
        };
        if (!model.DatabaseConfigured)
        {
            return View(model);
        }

        try
        {
            model.Currency = await _prices.GetCurrencyAsync();

            // Items already in the buyer's cart show "In cart" instead of "Add to cart".
            // (Reading the cart also removes items that are no longer Available; see CartService.)
            HashSet<int> inCart = (await _cart.GetCartAsync()).Items.Select(i => i.Id).ToHashSet();

            model.Items = (await _items.GetAllAsync())
                .Where(i => i.Status == Status.Available)
                .OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase)
                .Select(i => new StoreItemViewModel
                {
                    Id = i.Id,
                    Name = i.Name,
                    ImageUrl = ItemImages.Url(i.Img),
                    Server = ServerList.DisplayName(i.Server),
                    Price = _prices.Format(i.Price, model.Currency),
                    InCart = inCart.Contains(i.Id)
                })
                .ToList();
        }
        catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException or System.Text.Json.JsonException)
        {
            _logger.LogError(ex, "Loading the store failed");
            TempData["Error"] = "Could not load the store. Please try again in a moment.";
        }
        return View(model);
    }

    public IActionResult Privacy()
    {
        return View();
    }

    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error()
    {
        return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
    }
}
