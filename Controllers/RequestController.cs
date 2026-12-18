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
        private readonly ItemCatalog _catalog;   // the only items buyers may request (wwwroot/data/items.json)
        private readonly ICurrentUser _user;
        private readonly ILogger<RequestController> _logger;

        public RequestController(RequestRepository requests, ItemCatalog catalog, ICurrentUser user, ILogger<RequestController> logger)
        {
            _requests = requests;
            _catalog = catalog;
            _user = user;
            _logger = logger;
        }

        [HttpGet]
        public IActionResult Index(bool submitted = false)
        {
            ViewData["Title"] = "Request an item";
            RequestFormViewModel model = BuildModel(new RequestFormInput());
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
            // Buyers may only request items that are in the catalog. Save the catalog's spelling of the name.
            string? listedName = _catalog.FindByName(input.ItemName)?.Name;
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
                return View(BuildModel(input));
            }

            try
            {
                // One OPEN request per buyer + item + server.
                if (await _requests.HasOpenRequestAsync(_user.Uid, listedName!, input.ServerName!))
                {
                    ModelState.AddModelError(string.Empty, "You already have an open request for this item on this server.");
                    return View(BuildModel(input));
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
                return View(BuildModel(input));
            }

            // Post/Redirect/Get so a refresh does not send the request twice.
            return RedirectToAction(nameof(Index), new { submitted = true });
        }

        private RequestFormViewModel BuildModel(RequestFormInput input)
        {
            var model = new RequestFormViewModel
            {
                Input = input,
                Servers = ServerList.All.Select(s => s.Name).ToList(),
                AccountEmail = _user.Email
            };

            // Suggestions for the item box: every catalog item (already sorted by name), with its picture.
            // Img is the ready-to-use address ("/images/items/xxx.gif"), see Item.ImageUrlFor.
            model.KnownItems = _catalog.GetAll()
                .Select(item => new KnownItemViewModel { Name = item.Name, Img = item.ImageUrl })
                .ToList();
            return model;
        }
    }
}
