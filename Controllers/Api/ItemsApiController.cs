using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TibiaMarche_WebApp.Models;
using TibiaMarche_WebApp.Services.Data;
using TibiaMarche_WebApp.Services.Email;

namespace TibiaMarche_WebApp.Controllers.Api
{
    /// <summary>
    /// W16: admin-only API used by the Android app after Add Item saves. It sends the "your item is listed" emails
    /// for requests that match the new item (the email settings only exist on the web server). Works with the login
    /// cookie or a Firebase ID token (W15); a buyer's token gets 403.
    /// POST /api/items/{id}/notify-requests  ->  { "emailsSent": n }
    /// </summary>
    [ApiController]
    [Route("api/items")]
    [Authorize(Roles = Roles.Admin)]
    public class ItemsApiController : ControllerBase
    {
        private readonly ItemRepository _items;
        private readonly RequestNotifier _notifier;
        private readonly ILogger<ItemsApiController> _logger;

        public ItemsApiController(ItemRepository items, RequestNotifier notifier, ILogger<ItemsApiController> logger)
        {
            _items = items;
            _notifier = notifier;
            _logger = logger;
        }

        [HttpPost("{id:int}/notify-requests")]
        public async Task<IActionResult> NotifyRequests(int id, CancellationToken ct)
        {
            ItemRecord? item;
            try
            {
                item = await _items.GetAsync(id, ct);
            }
            catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException or System.Text.Json.JsonException)
            {
                _logger.LogError(ex, "Loading item {ItemId} for notifications failed", id);
                return StatusCode(StatusCodes.Status502BadGateway, new { error = "The database could not be reached." });
            }
            if (item == null)
            {
                return NotFound(new { error = "That item does not exist." });
            }
            if (item.Id == 0)
            {
                item.Id = id;
            }

            string siteUrl = $"{Request.Scheme}://{Request.Host}";
            int sent = await _notifier.NotifyForNewItemAsync(item, siteUrl, ct);
            return Ok(new { emailsSent = sent });
        }
    }
}
