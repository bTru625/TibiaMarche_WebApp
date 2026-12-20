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

    // The store. Visitors see CAD, buyers see their own currency, the admin gets sent to /Admin.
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

            // To show "In cart" instead of "Add to cart".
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
                    InCart = inCart.Contains(i.Id),

                    // Used by the filters in store.js
                    VocationKeys = VocationKeys(i.EffectiveVocations()),
                    PvpType = ServerList.Find(i.Server)?.Type.ToString() ?? string.Empty,
                    ServerName = i.Server,
                    Level = i.Level,
                    PriceValue = _prices.Amount(i.Price, model.Currency)
                })
                .ToList();

            BuildFilterOptions(model);
        }
        catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException or System.Text.Json.JsonException)
        {
            _logger.LogError(ex, "Loading the store failed");
            TempData["Error"] = "Could not load the store. Please try again in a moment.";
        }
        return View(model);
    }

    private static readonly Vocation[] RealVocations =
        Enum.GetValues<Vocation>().Where(v => v != Vocation.ANY).ToArray();

    // 0 = no level, Max is inclusive.
    private static readonly StoreFilterOption[] LevelRanges =
    {
        new() { Value = "none",    Label = "No level", Min = 0,   Max = 0 },
        new() { Value = "1-49",    Label = "1–49",     Min = 1,   Max = 49 },
        new() { Value = "50-99",   Label = "50–99",    Min = 50,  Max = 99 },
        new() { Value = "100-199", Label = "100–199",  Min = 100, Max = 199 },
        new() { Value = "200-299", Label = "200–299",  Min = 200, Max = 299 },
        new() { Value = "300-up",  Label = "300+",     Min = 300, Max = int.MaxValue }
    };

    // "knight druid", or "any" if every vocation can use it.
    private static string VocationKeys(IReadOnlyList<Vocation> vocations)
    {
        if (vocations.Contains(Vocation.ANY) || RealVocations.All(vocations.Contains))
        {
            return "any";
        }
        return string.Join(" ", vocations.Select(v => v.ToString().ToLowerInvariant()));
    }

    // Only lists values that some item in stock has, with the count.
    private static void BuildFilterOptions(StoreViewModel model)
    {
        List<StoreItemViewModel> items = model.Items;

        // "any" items count for every vocation.
        foreach (Vocation vocation in RealVocations)
        {
            string key = vocation.ToString().ToLowerInvariant();
            int count = items.Count(i => i.VocationKeys == "any" || i.VocationKeys.Split(' ').Contains(key));
            if (count > 0)
            {
                model.VocationOptions.Add(new StoreFilterOption { Value = key, Label = vocation.DisplayName(), Count = count });
            }
        }

        foreach (ServerType type in Enum.GetValues<ServerType>())
        {
            int count = items.Count(i => i.PvpType == type.ToString());
            if (count > 0)
            {
                model.PvpOptions.Add(new StoreFilterOption { Value = type.ToString(), Label = type.DisplayName(), Count = count });
            }
        }

        model.ServerOptions = items
            .Where(i => !string.IsNullOrEmpty(i.ServerName))
            .GroupBy(i => i.ServerName)
            .OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
            .Select(g => new StoreFilterOption { Value = g.Key, Label = g.Key, Count = g.Count() })
            .ToList();

        foreach (StoreFilterOption range in LevelRanges)
        {
            int count = items.Count(i => i.Level >= range.Min && i.Level <= range.Max);
            if (count > 0)
            {
                model.LevelOptions.Add(new StoreFilterOption
                {
                    Value = range.Value, Label = range.Label, Min = range.Min, Max = range.Max, Count = count
                });
            }
        }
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
