using TibiaMarche_WebApp.Models;
using TibiaMarche_WebApp.Services.Data;

namespace TibiaMarche_WebApp.Services.Email
{
    /// <summary>
    /// W16 / W31: after an item is added, emails the buyers who asked for it.
    ///
    /// Rules:
    ///  - The new item must match a RequestedItem (same name, server and level).
    ///  - It must be the FIRST matching item in the store that is not Sold or Delivered. If another one was
    ///    already there, the buyers were told about that one and nothing is sent.
    ///  - Only OPEN requests are emailed, one email per address (lower/upper case ignored), and a request is never
    ///    emailed twice for the same item (lastEmailItemId), so calling this again for the same item is harmless.
    ///  - After a successful send the request gets lastEmailSent and lastEmailItemId.
    ///  - A failed email is logged and skipped; it never stops the item from being saved or the other emails.
    /// </summary>
    public class RequestNotifier
    {
        private readonly RequestRepository _requests;
        private readonly ItemRepository _items;
        private readonly IEmailService _email;
        private readonly ILogger<RequestNotifier> _logger;

        public RequestNotifier(RequestRepository requests, ItemRepository items, IEmailService email, ILogger<RequestNotifier> logger)
        {
            _requests = requests;
            _items = items;
            _email = email;
            _logger = logger;
        }

        /// <summary>Returns how many emails were sent. <paramref name="siteUrl"/> is e.g. https://localhost:7000.</summary>
        public async Task<int> NotifyForNewItemAsync(ItemRecord item, string siteUrl, CancellationToken ct = default)
        {
            if (!_email.IsConfigured)
            {
                _logger.LogWarning("Request emails are not sent: Email:Username and Email:Password are not set (user-secrets).");
                return 0;
            }
            if (!RequestMatching.IsInStore(item))
            {
                return 0;
            }

            try
            {
                // An item can match more than one RequestedItem: the "any level" one (level 0, new requests) and an
                // older one with this exact level. Notify the buyers of every match that was not already fulfilled.
                Dictionary<string, RequestedItemRecord> wanted = await _requests.GetRequestedItemsAsync(ct);
                List<RequestedItemRecord> targets = wanted.Values
                    .Where(w => w.Id != null && RequestMatching.Matches(item, w))
                    .ToList();
                if (targets.Count == 0)
                {
                    return 0;
                }

                // Skip a RequestedItem when another matching item is already in the store (its buyers were told then).
                List<ItemRecord> all = await _items.GetAllAsync(ct);
                HashSet<string> targetKeys = targets
                    .Where(t => !all.Any(i => i.Id != item.Id && RequestMatching.Matches(i, t) && RequestMatching.IsInStore(i)))
                    .Select(t => t.Id!)
                    .ToHashSet();
                if (targetKeys.Count == 0)
                {
                    return 0;
                }

                List<RequestRecord> open = (await _requests.GetAllAsync(ct))
                    .Where(r => r.Status == Request.RequestStatus.OPEN
                                && targetKeys.Contains(r.RequestedItemKey)
                                && r.LastEmailItemId != item.Id
                                && !string.IsNullOrWhiteSpace(r.NotifyEmail))
                    .ToList();

                int sent = 0;
                foreach (IGrouping<string, RequestRecord> group in open.GroupBy(r => r.NotifyEmail!.Trim(), StringComparer.OrdinalIgnoreCase))
                {
                    try
                    {
                        await _email.SendAsync(group.Key, $"Your requested item is available: {item.Name}", BuildBody(item, siteUrl), ct);
                        sent++;
                        foreach (RequestRecord request in group)
                        {
                            if (request.Id != null)
                            {
                                await _requests.MarkEmailSentAsync(request.Id, item.Id, ct);
                            }
                        }
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        _logger.LogError(ex, "Could not email a request notification for item {ItemId}", item.Id);
                    }
                }
                return sent;
            }
            catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException or System.Text.Json.JsonException)
            {
                _logger.LogError(ex, "Could not look up requests for item {ItemId}", item.Id);
                return 0;
            }
        }

        private static string BuildBody(ItemRecord item, string siteUrl)
        {
            string root = siteUrl.TrimEnd('/');
            return "Good news! An item you asked for on TibiaMarché is now listed.\n\n"
                + $"{item.Name}\n"
                + $"Server: {item.Server}\n"
                + $"Level: {item.Level}\n"
                + $"Price: ${item.Price:0.00} CAD\n\n"
                + $"Open the store: {root}\n"
                + $"Your requests: {root}/Request/Mine\n\n"
                + "Each item can only be bought once, so the first buyer to check out gets it. "
                + "If someone else buys it first, your request stays open for the next one.\n\n"
                + "TibiaMarché";
        }
    }
}
