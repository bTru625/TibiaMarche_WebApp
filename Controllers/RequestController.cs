using Microsoft.AspNetCore.Mvc;
using TibiaMarche_WebApp.Models;
using TibiaMarche_WebApp.Models.ViewModels;
using TibiaMarche_WebApp.Services.Auth;
using TibiaMarche_WebApp.Services.Data;
using RequestStatus = TibiaMarche_WebApp.Models.Request.RequestStatus;

namespace TibiaMarche_WebApp.Controllers
{
    /// <summary>
    /// S5 / W31 [Web] Buyer "Request an item" form (/Request) and "My requests" (/Request/Mine). A request points to
    /// a shared RequestedItem (item + server + level) and is fulfilled automatically while a matching item is in the
    /// store. The admin list of RequestedItems lives in AdminController.Requests.
    ///
    /// Guests may open the form; when a guest submits, they are sent to Login and come back to the form.
    /// </summary>
    [BlockAdmin]
    public class RequestController : Controller
    {
        private readonly RequestRepository _requests;
        private readonly ItemRepository _items;
        private readonly ICurrentUser _user;
        private readonly ILogger<RequestController> _logger;

        public RequestController(RequestRepository requests, ItemRepository items, ICurrentUser user, ILogger<RequestController> logger)
        {
            _requests = requests;
            _items = items;
            _user = user;
            _logger = logger;
        }

        [HttpGet]
        public async Task<IActionResult> Index(bool submitted = false)
        {
            ViewData["Title"] = "Request an item";
            RequestFormViewModel model = await BuildModelAsync(new RequestFormInput());
            model.Submitted = submitted;
            return View(model);
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Index(RequestFormInput input)
        {
            ViewData["Title"] = "Request an item";

            // Guests log in first and come back to this form (local path only).
            if (!_user.IsAuthenticated)
            {
                string returnUrl = Url.Action(nameof(Index), "Request") ?? "/Request";
                return RedirectToAction("Login", "Account", new { returnUrl });
            }

            input.ItemName = input.ItemName?.Trim();
            // Buyers may only request items on the hardcoded list (decided 2026-12-02). Save the list's spelling.
            // TODO: ItemNameList holds PLACEHOLDER names. Update it (here and on Android) with the real list.
            string? listedName = ItemNameList.Find(input.ItemName);
            if (!string.IsNullOrEmpty(input.ItemName) && listedName == null)
            {
                ModelState.AddModelError("Input.ItemName", "That item can't be requested. Choose an item from the list.");
            }
            if (!ServerList.Exists(input.ServerName))
            {
                ModelState.AddModelError("Input.ServerName", "Choose a server from the list.");
            }
            if (!ModelState.IsValid)
            {
                return View(await BuildModelAsync(input));
            }

            try
            {
                int level = input.Level!.Value;

                // W31: if a matching item is already in the store (not Sold or Delivered) there is nothing to wait for.
                // Show it instead of making a request.
                var wanted = new RequestedItemRecord { ItemName = listedName!, ServerName = input.ServerName!, Level = level };
                List<ItemRecord> inStore = _items.IsConfigured
                    ? (await _items.GetAllAsync()).Where(i => RequestMatching.Matches(i, wanted) && RequestMatching.IsInStore(i)).ToList()
                    : new List<ItemRecord>();
                if (inStore.Count > 0)
                {
                    RequestFormViewModel inStoreModel = await BuildModelAsync(input);
                    inStoreModel.AlreadyInStore = true;
                    inStoreModel.InStore = inStore.Where(RequestMatching.IsBuyable).Select(ToListing).ToList();
                    return View(inStoreModel);
                }

                // One OPEN request per buyer + item + server + level.
                string key = RequestRepository.BuildKey(listedName, input.ServerName, level);
                if (await _requests.HasOpenRequestAsync(_user.Uid, key))
                {
                    ModelState.AddModelError(string.Empty, "You already have an open request for this item, server and level.");
                    return View(await BuildModelAsync(input));
                }

                await _requests.EnsureRequestedItemAsync(listedName!, input.ServerName!, level);
                await _requests.AddAsync(new RequestRecord
                {
                    RequestedItemKey = key,
                    BuyerId = _user.Uid,
                    NotifyEmail = input.UseAltEmail ? input.AltEmail!.Trim() : _user.Email,
                    CreatedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                    Status = RequestStatus.OPEN
                });
            }
            catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException or System.Text.Json.JsonException)
            {
                _logger.LogError(ex, "Saving a request failed");
                ModelState.AddModelError(string.Empty, "We couldn't save your request. Please try again in a moment.");
                return View(await BuildModelAsync(input));
            }

            // Post/Redirect/Get so a refresh does not send the request twice.
            return RedirectToAction(nameof(Index), new { submitted = true });
        }

        // ===================== My requests (W31) =====================

        [HttpGet]
        public async Task<IActionResult> Mine()
        {
            ViewData["Title"] = "My requests";
            if (!_user.IsAuthenticated)
            {
                return RedirectToAction("Login", "Account", new { returnUrl = Url.Action(nameof(Mine), "Request") ?? "/Request/Mine" });
            }

            var model = new MyRequestsViewModel { DatabaseConfigured = _requests.IsConfigured };
            if (!model.DatabaseConfigured)
            {
                return View(model);
            }

            try
            {
                Dictionary<string, RequestedItemRecord> wanted = await _requests.GetRequestedItemsAsync();
                List<ItemRecord> items = _items.IsConfigured ? await _items.GetAllAsync() : new List<ItemRecord>();

                foreach (RequestRecord request in (await _requests.GetForBuyerAsync(_user.Uid))
                    .Where(r => r.Status == RequestStatus.OPEN && wanted.ContainsKey(r.RequestedItemKey))
                    .OrderByDescending(r => r.CreatedAt))
                {
                    RequestedItemRecord target = wanted[request.RequestedItemKey];
                    List<ItemRecord> matches = items.Where(i => RequestMatching.Matches(i, target) && RequestMatching.IsInStore(i)).ToList();
                    model.Requests.Add(new MyRequestViewModel
                    {
                        Id = request.Id ?? string.Empty,
                        ItemName = target.ItemName,
                        ServerName = target.ServerName,
                        Level = target.Level,
                        CreatedAt = DateTimeOffset.FromUnixTimeMilliseconds(request.CreatedAt),
                        IsFulfilled = matches.Count > 0,
                        Available = matches.Where(RequestMatching.IsBuyable).Select(ToListing).ToList()
                    });
                }
            }
            catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException or System.Text.Json.JsonException)
            {
                _logger.LogError(ex, "Loading the buyer's requests failed");
                TempData["Error"] = "Could not load your requests. Please try again in a moment.";
            }
            return View(model);
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Cancel(string id)
        {
            if (!_user.IsAuthenticated)
            {
                return RedirectToAction("Login", "Account", new { returnUrl = Url.Action(nameof(Mine), "Request") ?? "/Request/Mine" });
            }

            try
            {
                RepoResult result = await _requests.CancelAsync(id, _user.Uid);
                if (result.Ok)
                {
                    TempData["Message"] = result.Message;
                }
                else
                {
                    TempData["Error"] = result.Message;
                }
            }
            catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException or System.Text.Json.JsonException)
            {
                _logger.LogError(ex, "Cancelling a request failed");
                TempData["Error"] = "We couldn't cancel the request. Please try again in a moment.";
            }
            return RedirectToAction(nameof(Mine));
        }

        private static ListingViewModel ToListing(ItemRecord item)
        {
            return new ListingViewModel
            {
                ItemId = item.Id,
                Name = item.Name,
                Server = item.Server,
                Level = item.Level,
                PriceCad = item.Price,
                Img = item.Img
            };
        }

        private async Task<RequestFormViewModel> BuildModelAsync(RequestFormInput input)
        {
            var model = new RequestFormViewModel
            {
                Input = input,
                Servers = ServerList.All.Select(s => s.Name).ToList(),
                AccountEmail = _user.Email
            };

            // Suggestions for the item box come from ItemNameList (the only items buyers may request).
            // TODO: ItemNameList holds PLACEHOLDER names. Update it with the real list; these suggestions follow it.
            // Pictures are matched by name from items already in the catalogue, when there are any.
            var images = new Dictionary<string, string?>();
            if (_items.IsConfigured)
            {
                try
                {
                    foreach (var item in await _items.GetAllAsync())
                    {
                        images.TryAdd(RequestRepository.Normalise(item.Name), item.Img);
                    }
                }
                catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException or System.Text.Json.JsonException)
                {
                    _logger.LogWarning(ex, "Could not load item pictures for the request form");
                }
            }
            model.KnownItems = ItemNameList.All
                .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
                .Select(n => new KnownItemViewModel { Name = n, Img = images.GetValueOrDefault(RequestRepository.Normalise(n)) ?? string.Empty })
                .ToList();
            return model;
        }
    }
}
