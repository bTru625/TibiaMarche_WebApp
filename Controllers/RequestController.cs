using Microsoft.AspNetCore.Mvc;
using TibiaMarche_WebApp.Models;
using TibiaMarche_WebApp.Models.ViewModels;
using TibiaMarche_WebApp.Services.Auth;
using TibiaMarche_WebApp.Services.Data;
using RequestStatus = TibiaMarche_WebApp.Models.Request.RequestStatus;

namespace TibiaMarche_WebApp.Controllers
{
    /// <summary>
    /// S5 [Web] Buyer "Request an item" form (/Request). Saves to requests/{key} with the same fields
    /// as Android. The admin table that groups these lives in AdminController.Requests.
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
                // One OPEN request per buyer + item + server.
                if (await _requests.HasOpenRequestAsync(_user.Uid, listedName!, input.ServerName!))
                {
                    ModelState.AddModelError(string.Empty, "You already have an open request for this item on this server.");
                    return View(await BuildModelAsync(input));
                }

                await _requests.AddAsync(new RequestRecord
                {
                    ItemName = listedName!,
                    ServerName = input.ServerName!,
                    BuyerId = _user.Uid,
                    NotifyEmail = input.UseAltEmail ? input.AltEmail!.Trim() : _user.Email,
                    CreatedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                    Status = RequestStatus.OPEN
                });
            }
            catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException)
            {
                _logger.LogError(ex, "Saving a request failed");
                ModelState.AddModelError(string.Empty, "We couldn't save your request. Please try again in a moment.");
                return View(await BuildModelAsync(input));
            }

            // Post/Redirect/Get so a refresh does not send the request twice.
            return RedirectToAction(nameof(Index), new { submitted = true });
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
