using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RequestStatus = TibiaMarche_WebApp.Models.Request.RequestStatus;
using TibiaMarche_WebApp.Models;
using TibiaMarche_WebApp.Models.ViewModels;
using TibiaMarche_WebApp.Services.Auth;
using TibiaMarche_WebApp.Services.Data;
using TibiaMarche_WebApp.Services.Email;
using TibiaMarche_WebApp.Services.ExchangeRates;
using TibiaMarche_WebApp.Services.SiteMaintenance;

namespace TibiaMarche_WebApp.Controllers
{
    /// <summary>
    /// S4/S5 [Web] Admin area: All Items (start page) with edit/delete/price/hold, buyer requests table.
    ///
    /// Index (/Admin) is the All Items table: the admin start page the "TibiaMarché ADMIN" logo links to.
    /// Maintenance (W22): see the Maintenance actions near the end of this file.
    ///
    /// Admin navbar highlighting: every admin page sets ViewData["AdminSection"]
    /// to "Items", "Requests", "Deliveries" or "Maintenance".
    ///
    /// Every action needs the admin role, checked here in the server code ([RequireRole]), not only in
    /// the views. Every POST is protected by the antiforgery token (the form tag helper adds it).
    /// </summary>
    
    // Only admins: visitors go to the login page, buyers go back to Home (see Program.cs).
  [RequireRole(Roles.Admin)]  
  [Authorize(Roles = Roles.Admin)]
    public class AdminController : Controller
    {
        private const int PageSize = 10;

        private readonly ItemRepository _items;
        private readonly RequestRepository _requests;
        private readonly SettingsRepository _settings;
        private readonly ExchangeRateService _exchangeRates;
        private readonly ItemCatalog _catalog;          // Add Item: the item names and their game data
        private readonly RequestNotifier _notifier;     // Add Item: emails buyers who asked for the new item
        private readonly ICurrentUser _user;            // Add Item / Deliveries: the admin's uid
        private readonly OrderRepository _orderData;    // Deliveries: reads the orders
        private readonly OrderService _orders;          // Deliveries: Mark delivered
        private readonly MaintenanceState _maintenanceState;      // W22: is maintenance on? (also: release goes to Maintenance)
        private readonly MaintenanceService _maintenanceService;  // W22: start / stop
        private readonly ILogger<AdminController> _logger;

        public AdminController(
            ItemRepository items,
            RequestRepository requests,
            SettingsRepository settings,
            ExchangeRateService exchangeRates,
            ItemCatalog catalog,
            RequestNotifier notifier,
            ICurrentUser user,
            OrderRepository orderData,
            OrderService orders,
            MaintenanceState maintenanceState,
            MaintenanceService maintenanceService,
            ILogger<AdminController> logger)
        {
            _items = items;
            _requests = requests;
            _settings = settings;
            _exchangeRates = exchangeRates;
            _catalog = catalog;
            _notifier = notifier;
            _user = user;
            _orderData = orderData;
            _orders = orders;
            _maintenanceState = maintenanceState;
            _maintenanceService = maintenanceService;
            _logger = logger;
        }

        // ===================== All Items (admin start page, /Admin) =====================

        [HttpGet]
        public async Task<IActionResult> Index(int page = 1)
        {
            ViewData["AdminSection"] = "Items";
            ViewData["Title"] = "All Items";

            var model = new ItemListViewModel { DatabaseConfigured = _items.IsConfigured };
            if (!model.DatabaseConfigured)
            {
                return View(model);
            }

            try
            {
                List<ItemRecord> all = (await _items.GetAllAsync()).OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase).ThenBy(i => i.Id).ToList();
                double? goldRate = await _settings.GetGoldRateAsync();

                model.TotalItems = all.Count;
                model.TotalPages = Math.Max(1, (int)Math.Ceiling(all.Count / (double)PageSize));
                model.Page = Math.Clamp(page, 1, model.TotalPages);
                model.GoldRateMissing = goldRate == null;
                model.Rows = all
                    .Skip((model.Page - 1) * PageSize)
                    .Take(PageSize)
                    .Select(i => new ItemRowViewModel
                    {
                        Item = i,
                        BreakEven = GoldCalculator.BreakEven(i.GoldPaid, goldRate),
                        Locked = IsLocked(i.Status),
                        LockReason = LockReason(i.Status)
                    })
                    .ToList();
            }
            catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException or System.Text.Json.JsonException)
            {
                _logger.LogError(ex, "Loading items failed");
                TempData["Error"] = "Could not load the items. Check the database connection.";
            }
            return View(model);
        }

        // Old address (/Admin/Items) still works: it shows the same list.
        [HttpGet]
        public IActionResult Items(int page = 1) => RedirectToAction(nameof(Index), new { page });

        // EDITABLE-FIELDS RULE (decided by the project owner 2026-12-02, same on Android):
        // while an Item is Available, On Hold or Maintenance, the Admin may edit LEVEL and PRICE only.
        // Item, server and GOLD PAID are read-only (gold paid is fixed once the item is added; it is only
        // shown and used by the price calculator). In Cart, Sold and Delivered Items can never be edited
        // or deleted. Status is never edited on the edit form.

        [HttpGet]
        public async Task<IActionResult> ItemEdit(int id)
        {
            ViewData["AdminSection"] = "Items";
            ViewData["Title"] = "Edit Item";

            ItemRecord? item;
            double? goldRate;
            try
            {
                item = await _items.GetAsync(id);
                goldRate = await _settings.GetGoldRateAsync();
            }
            catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException or System.Text.Json.JsonException)
            {
                _logger.LogError(ex, "Loading item {Id} failed", id);
                TempData["Error"] = "Could not load the item. Check the database connection.";
                return RedirectToAction(nameof(Index));
            }
            if (item == null)
            {
                TempData["Error"] = "That item no longer exists.";
                return RedirectToAction(nameof(Index));
            }

            return View(BuildEditModel(item, goldRate, new ItemEditInput
            {
                Id = item.Id,
                Level = item.Level,
                Price = item.Price
            }));
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> ItemEdit(ItemEditInput input)
        {
            ViewData["AdminSection"] = "Items";
            ViewData["Title"] = "Edit Item";

            if (!ModelState.IsValid)
            {
                ItemRecord? current = await SafeAsync(() => _items.GetAsync(input.Id));
                if (current == null)
                {
                    TempData["Error"] = "That item no longer exists.";
                    return RedirectToAction(nameof(Index));
                }
                return View(BuildEditModel(current, await SafeAsync(() => _settings.GetGoldRateAsync()), input));
            }

            RepoResult result = await RunAsync(() => _items.UpdateAsync(input.Id, item =>
            {
                // Checked again on the Item as it is right now (it may just have gone into a cart).
                if (IsLocked(item.Status))
                {
                    return LockReason(item.Status);
                }
                item.Level = input.Level!.Value;
                item.Price = Math.Round(input.Price!.Value, 2);
                return null;
            }, "Item saved."));

            Flash(result);
            return RedirectToAction(nameof(Index));
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> ItemPrice(int id, double? price, int page = 1)
        {
            if (price == null || price <= 0 || price > 1_000_000 || double.IsNaN(price.Value))
            {
                TempData["Error"] = "Enter a new price greater than 0.";
                return RedirectToAction(nameof(Index), new { page });
            }

            RepoResult result = await RunAsync(() => _items.UpdateAsync(id, item =>
            {
                if (IsLocked(item.Status))
                {
                    return LockReason(item.Status);
                }
                item.Price = Math.Round(price.Value, 2);
                return null;
            }, "Price updated."));

            Flash(result);
            return RedirectToAction(nameof(Index), new { page });
        }

        // Admin hold: Available -> On Hold. Never allowed for an Item that is In Cart.
        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> ItemHold(int id, string? returnTo, int page = 1)
        {
            RepoResult result = await RunAsync(() => _items.UpdateAsync(id, item =>
            {
                if (item.Status != Status.Available)
                {
                    return item.Status == Status.In_Cart
                        ? "That item is in a cart right now, so it cannot be put on hold."
                        : $"Only an Available item can be put on hold (this one is {item.Status.DisplayName()}).";
                }
                item.Status = Status.On_Hold;
                return null;
            }, "Item put on hold."));

            Flash(result);
            return BackTo(returnTo, id, page);
        }

        // Release: On Hold -> Available. While maintenance holds the items (W22: active, or the countdown of a manual
        // maintenance) it goes to Maintenance instead, and becomes Available when maintenance ends.
        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> ItemRelease(int id, string? returnTo, int page = 1)
        {
            bool maintenanceHoldsItems = (await _maintenanceState.GetAsync()).ItemsAreHeld;
            RepoResult result = await RunAsync(() => _items.UpdateAsync(id, item =>
            {
                if (item.Status != Status.On_Hold)
                {
                    return $"Only an item on hold can be released (this one is {item.Status.DisplayName()}).";
                }
                item.Status = maintenanceHoldsItems ? Status.Maintenance : Status.Available;
                return null;
            }, maintenanceHoldsItems ? "Item released. It goes to Maintenance and becomes Available when maintenance ends." : "Item released."));

            Flash(result);
            return BackTo(returnTo, id, page);
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> ItemDelete(int id, int page = 1)
        {
            RepoResult result = await RunAsync(() => _items.DeleteAsync(id,
                item => IsLocked(item.Status) ? LockReason(item.Status) : null,
                "Item deleted."));

            Flash(result);
            return RedirectToAction(nameof(Index), new { page });
        }

        // ===================== Add Item (/Admin/ItemAdd) =====================
        // Works like the Android Add Item screen (AdminAddItemActivity + ItemRepository.add): same fields,
        // same messages and the same data written to items/{id}. Unlike Edit Item, gold paid can be typed
        // here (it is fixed once the item exists).

        private const int MaxLevel = 5000;

        [HttpGet]
        public async Task<IActionResult> ItemAdd()
        {
            // A fresh form: profit 10 and vocation Any (same defaults as Android).
            return View(await BuildAddModelAsync(NewAddInput()));
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> ItemAdd(ItemAddInput input)
        {
            // Every field is checked here, by hand, so the messages are the same as on Android.
            // ASP.NET's own binding errors (for example a made-up vocation name) are replaced by ours.
            ModelState.Clear();
            List<Vocation> vocations = input.Vocations?.Distinct().ToList() ?? new List<Vocation>();

            // 1. Item: only names from the catalog. The catalog's spelling is the one saved.
            Item? catalogItem = _catalog.FindByName(input.ItemName);
            if (catalogItem == null)
            {
                ModelState.AddModelError("Input.ItemName", "Choose an item.");
            }

            // 2. Server: only worlds from ServerList (the form sends the plain name, e.g. "Antica").
            Server? server = ServerList.Find(input.Server);
            if (server == null)
            {
                ModelState.AddModelError("Input.Server", "Choose a server.");
            }

            // 3. Level: whole number from 1 to 5000.
            if (!int.TryParse(input.Level?.Trim(), out int level) || level < 1 || level > MaxLevel)
            {
                ModelState.AddModelError("Input.Level", "Level must be between 1 and 5000.");
            }

            // 4. Vocations: at least one. Any means every vocation, so it is never saved together with others.
            if (vocations.Count == 0)
            {
                ModelState.AddModelError("Input.Vocations", "Choose at least one vocation.");
            }
            else if (vocations.Contains(Vocation.ANY))
            {
                vocations = new List<Vocation> { Vocation.ANY };
            }

            // 5. Image (optional): a catalog picture "items/..." or an http(s) link. Same rule as Android.
            string img = input.Img?.Trim() ?? string.Empty;
            if (img.Length > 0 && !IsValidImage(img))
            {
                ModelState.AddModelError("Input.Img", "The image must be a catalog picture (items/…) or a link starting with http:// or https://.");
            }

            // 6. Gold paid: whole number, 0 or more, and it must fit in an int (the website stores it as 32 bits).
            if (!int.TryParse(input.GoldPaid?.Trim(), out int goldPaid) || goldPaid < 0)
            {
                ModelState.AddModelError("Input.GoldPaid", "Gold paid must be a whole number of 0 or more.");
            }

            // 7. Price: more than 0 and at most 1,000,000 CAD. A comma is accepted as the decimal point.
            string priceText = (input.Price ?? string.Empty).Trim().Replace(',', '.');
            if (!double.TryParse(priceText, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double price)
                || double.IsNaN(price) || !(price > 0) || price > 1_000_000)
            {
                ModelState.AddModelError("Input.Price", "Price must be greater than 0.");
            }

            // The admin's uid from the login (never from the form).
            string? uid = _user.Uid;
            if (string.IsNullOrEmpty(uid))
            {
                ModelState.AddModelError(string.Empty, "Please sign in again.");
            }

            if (!ModelState.IsValid)
            {
                input.Vocations = vocations;
                return View(await BuildAddModelAsync(input));
            }

            // All checked: save it (the ! tells the compiler these are not null, which the checks above made sure of).
            var newItem = new NewItem(
                catalogItem!.Name,
                server!.Name,
                level,
                goldPaid,
                price,
                img,
                input.Description?.Trim() ?? string.Empty,
                vocations,
                uid!);

            RepoResult result;
            ItemRecord? saved = null;
            try
            {
                (result, saved) = await _items.AddAsync(newItem);
            }
            catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException or System.Text.Json.JsonException)
            {
                _logger.LogError(ex, "Adding an item failed");
                result = new RepoResult(false, "Could not reach the database. Nothing was changed.");
            }

            if (!result.Ok || saved == null)
            {
                // Keep what the admin typed so they can press Save again.
                ModelState.AddModelError(string.Empty, result.Message);
                input.Vocations = vocations;
                return View(await BuildAddModelAsync(input));
            }

            // W16: email the buyers whose request matches the new item (what Android asks for through
            // POST /api/items/{id}/notify-requests). The item is already saved, so a failure here is only logged.
            try
            {
                string siteUrl = $"{Request.Scheme}://{Request.Host}";
                await _notifier.NotifyForNewItemAsync(saved, siteUrl);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Request emails for new item {Id} failed", saved.Id);
            }

            // Back to an empty form, ready for the next item (Post/Redirect/Get, so a refresh does not add it twice).
            TempData["Message"] = result.Message;   // "Item added."
            return RedirectToAction(nameof(ItemAdd));
        }

        /// <summary>An empty Add Item form with the defaults: vocation Any, profit 10.</summary>
        private static ItemAddInput NewAddInput()
        {
            return new ItemAddInput
            {
                Vocations = new List<Vocation> { Vocation.ANY },
                Profit = "10"
            };
        }

        /// <summary>Same as Android's ItemImages.isValid: "items/..." or a link starting with http:// or https://.</summary>
        private static bool IsValidImage(string img)
        {
            return img.StartsWith("items/", StringComparison.Ordinal)
                || img.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                || img.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
        }

        private async Task<ItemAddViewModel> BuildAddModelAsync(ItemAddInput input)
        {
            ViewData["AdminSection"] = "Items";
            ViewData["Title"] = "New Item";

            var model = new ItemAddViewModel
            {
                Input = input,
                Catalog = _catalog.GetAll(),
                DatabaseConfigured = _items.IsConfigured
            };
            if (model.DatabaseConfigured)
            {
                // No gold rate (or the read failed) just means the price helper shows n/a.
                model.GoldRate = await SafeAsync(() => _settings.GetGoldRateAsync());
            }
            return model;
        }

        // ===================== Requests =====================

        // W31: one row per RequestedItem (item + server + level) with the number of OPEN requests. There is no Fulfil
        // button: a request is fulfilled automatically while a matching item is in the store.
        [HttpGet]
        public async Task<IActionResult> Requests()
        {
            ViewData["AdminSection"] = "Requests";
            ViewData["Title"] = "Item Requests";

            var model = new RequestListViewModel { DatabaseConfigured = _requests.IsConfigured };
            if (!model.DatabaseConfigured)
            {
                return View(model);
            }

            try
            {
                List<RequestRecord> all = await _requests.GetAllAsync();
                Dictionary<string, RequestedItemRecord> wanted = await _requests.GetRequestedItemsAsync();
                model.Groups = all
                    .Where(r => r.Status == RequestStatus.OPEN && wanted.ContainsKey(r.RequestedItemKey))
                    .GroupBy(r => r.RequestedItemKey)
                    .Select(g => new RequestGroupViewModel
                    {
                        ItemName = wanted[g.Key].ItemName,
                        ServerName = wanted[g.Key].ServerName,
                        // Small picture next to the name: from the item catalog (wwwroot/data/items.json).
                        ImageUrl = _catalog.FindByName(wanted[g.Key].ItemName)?.ImageUrl ?? ItemImages.Url(null),
                        Count = g.Count(),
                        Latest = DateTimeOffset.FromUnixTimeMilliseconds(g.Max(r => r.CreatedAt))
                    })
                    .OrderByDescending(g => g.Count)
                    .ThenBy(g => g.ItemName, StringComparer.OrdinalIgnoreCase)
                    .ToList();
            }
            catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException or System.Text.Json.JsonException)
            {
                _logger.LogError(ex, "Loading requests failed");
                TempData["Error"] = "Could not load the requests. Check the database connection.";
            }
            return View(model);
        }

        // ===================== Deliveries (orders to hand over in the game) =====================
        // Paid orders, OLDEST first (the promise is delivery within 1 hour), each with "Mark delivered".
        // Below: orders whose payment went wrong (refund them) and the last 20 delivered.

        [HttpGet]
        public async Task<IActionResult> Deliveries()
        {
            ViewData["AdminSection"] = "Deliveries";
            ViewData["Title"] = "Deliveries";

            var model = new DeliveriesViewModel { DatabaseConfigured = _orderData.IsConfigured };
            if (!model.DatabaseConfigured)
            {
                return View(model);
            }

            try
            {
                List<Order> all = (await _orderData.GetAllAsync()).Select(Order.FromRecord).ToList();
                model.ToDeliver = all
                    .Where(o => o.Status == OrderStatus.Paid)
                    .OrderBy(o => o.PaidAt)
                    .ToList();
                model.NeedRefund = all
                    .Where(o => o.Status == OrderStatus.PaymentProblem)
                    .OrderByDescending(o => o.PaidAt)
                    .ToList();
                model.RecentlyDelivered = all
                    .Where(o => o.Status == OrderStatus.Delivered)
                    .OrderByDescending(o => o.DeliveredAt)
                    .Take(20)
                    .ToList();
            }
            catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException or System.Text.Json.JsonException)
            {
                _logger.LogError(ex, "Loading orders failed");
                TempData["Error"] = "Could not load the orders. Check the database connection.";
            }
            return View(model);
        }

        // "Mark delivered": the order was handed over in the game. OrderService checks it is still Paid.
        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> DeliverOrder(int id)
        {
            RepoResult result;
            try
            {
                result = await _orders.MarkDeliveredAsync(id, _user.Uid ?? string.Empty);
            }
            catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException or System.Text.Json.JsonException)
            {
                _logger.LogError(ex, "Marking order {Id} delivered failed", id);
                result = new RepoResult(false, "Could not reach the database. Nothing was changed.");
            }
            Flash(result);
            return RedirectToAction(nameof(Deliveries));
        }

        // ===================== Gold rate (decided 2026-12-02) =====================
        // settings/goldRate: CAD per 1,000,000 gold. Read by the item price calculators on both apps.
        // TODO(B): revisit where this screen lives long-term (see the project Todo, 2026-12-02).

        [HttpGet]
        public async Task<IActionResult> GoldRate()
        {
            ViewData["AdminSection"] = "GoldRate";
            ViewData["Title"] = "Gold rate";

            // W23: refresh status of the currency rates (read from memory, so it works even without the database).
            var model = new GoldRateViewModel
            {
                DatabaseConfigured = _items.IsConfigured,
                ExchangeRates = _exchangeRates.GetStatus()
            };
            if (model.DatabaseConfigured)
            {
                try
                {
                    model.Rate = await _settings.GetGoldRateAsync();
                }
                catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException or System.Text.Json.JsonException)
                {
                    _logger.LogError(ex, "Loading the gold rate failed");
                    TempData["Error"] = "Could not load the gold rate. Check the database connection.";
                }
            }
            return View(model);
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> GoldRate(double? rate)
        {
            if (rate == null || rate <= 0 || rate > 1_000_000 || double.IsNaN(rate.Value) || double.IsInfinity(rate.Value))
            {
                TempData["Error"] = "Enter a gold rate greater than 0.";
                return RedirectToAction(nameof(GoldRate));
            }

            try
            {
                await _settings.SetGoldRateAsync(Math.Round(rate.Value, 2));
                TempData["Message"] = $"Gold rate saved: {rate.Value:0.00} CAD per 1,000,000 gold.";
            }
            catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException)
            {
                _logger.LogError(ex, "Saving the gold rate failed");
                TempData["Error"] = "Could not save the gold rate. Check the database connection.";
            }
            return RedirectToAction(nameof(GoldRate));
        }

        // ===================== Maintenance (W22) =====================

        // Status of the maintenance, and the buttons to start a manual (emergency) one or stop the running one.
        [HttpGet]
        public async Task<IActionResult> Maintenance()
        {
            ViewData["AdminSection"] = "Maintenance";
            ViewData["Title"] = "Maintenance";
            return View(new MaintenanceViewModel
            {
                DatabaseConfigured = _items.IsConfigured,
                Status = await _maintenanceState.GetAsync()
            });
        }

        // Emergency maintenance: the 5-minute countdown first, then the site closes until an admin stops it.
        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> MaintenanceStart()
        {
            RepoResult result = await RunAsync(() => _maintenanceService.StartManualAsync(_user.Uid ?? string.Empty));
            Flash(result);
            return RedirectToAction(nameof(Maintenance));
        }

        // Stops the maintenance that is planned or running (manual or daily): items go back to Available.
        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> MaintenanceStop()
        {
            RepoResult result = await RunAsync(() => _maintenanceService.StopAsync());
            Flash(result);
            return RedirectToAction(nameof(Maintenance));
        }

        // ===================== Helpers =====================

        private static bool IsLocked(Status status)
            => status == Status.In_Cart || status == Status.Sold || status == Status.Delivered;

        private static string LockReason(Status status) => status switch
        {
            Status.In_Cart => "This item is in a buyer's cart, so it cannot be changed or deleted right now.",
            Status.Sold => "This item is sold and waiting for delivery, so it cannot be changed or deleted.",
            Status.Delivered => "This item has been delivered, so it cannot be changed or deleted.",
            _ => string.Empty
        };

        private static ItemEditViewModel BuildEditModel(ItemRecord item, double? goldRate, ItemEditInput input)
        {
            input.Id = item.Id;
            return new ItemEditViewModel
            {
                Item = item,
                Input = input,
                GoldRate = goldRate,
                Locked = IsLocked(item.Status),
                LockReason = LockReason(item.Status)
            };
        }

        private void Flash(RepoResult result)
        {
            TempData[result.Ok ? "Message" : "Error"] = result.Message;
        }

        // Only whitelisted places: never redirect to a URL taken from the request.
        private IActionResult BackTo(string? returnTo, int id, int page)
        {
            return returnTo == "edit"
                ? RedirectToAction(nameof(ItemEdit), new { id })
                : RedirectToAction(nameof(Index), new { page });
        }

        private async Task<RepoResult> RunAsync(Func<Task<RepoResult>> action)
        {
            try
            {
                return await action();
            }
            catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException or System.Text.Json.JsonException)
            {
                _logger.LogError(ex, "Item change failed");
                return new RepoResult(false, "Could not reach the database. Nothing was changed.");
            }
        }

        private async Task<T> SafeAsync<T>(Func<Task<T>> read)
        {
            try
            {
                return await read();
            }
            catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException or System.Text.Json.JsonException)
            {
                _logger.LogError(ex, "Database read failed");
                return default!;
            }
        }

        private ViewResult ComingSoon(string section, string title, string description, string sprint)
        {
            ViewData["AdminSection"] = section;
            ViewData["Title"] = title;
            ViewData["Description"] = description;
            ViewData["Sprint"] = sprint;
            return View("ComingSoon");
        }
    }
}
