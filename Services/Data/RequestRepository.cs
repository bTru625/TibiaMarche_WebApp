using System.Text.RegularExpressions;
using TibiaMarche_WebApp.Models;
using TibiaMarche_WebApp.Services.Firebase;

namespace TibiaMarche_WebApp.Services.Data
{
    /// <summary>
    /// Buyer item requests (W31). requests/{pushKey} hold one buyer's request and point to a shared
    /// requestedItems/{key} (item name + server + level). Same field names as the Android app.
    /// </summary>
    public class RequestRepository
    {
        private const string Root = "requests";
        private const string RequestedRoot = "requestedItems";
        private readonly RealtimeDatabaseClient _db;

        public RequestRepository(RealtimeDatabaseClient db)
        {
            _db = db;
        }

        public bool IsConfigured => _db.IsConfigured;

        /// <summary>
        /// The key of the RequestedItem for an item name + server + level: each of name and server is lower-cased,
        /// has its spaces collapsed, and every character that is not a-z or 0-9 becomes "_"; the three parts are
        /// joined with "__". Example: "Magic Plate Armor", "Antica", 100 -> "magic_plate_armor__antica__100".
        /// The Android app builds the same key.
        /// </summary>
        public static string BuildKey(string? itemName, string? serverName, int level)
        {
            return $"{KeyPart(itemName)}__{KeyPart(serverName)}__{level}";
        }

        private static string KeyPart(string? text)
        {
            return Regex.Replace(Normalise(text), "[^a-z0-9]", "_");
        }

        // ===================== RequestedItems =====================

        public async Task<Dictionary<string, RequestedItemRecord>> GetRequestedItemsAsync(CancellationToken ct = default)
        {
            Dictionary<string, RequestedItemRecord>? all =
                await _db.GetAsync<Dictionary<string, RequestedItemRecord>>(RequestedRoot, ct);
            var result = new Dictionary<string, RequestedItemRecord>();
            if (all == null)
            {
                return result;
            }
            foreach (KeyValuePair<string, RequestedItemRecord> entry in all)
            {
                entry.Value.Id = entry.Key;
                result[entry.Key] = entry.Value;
            }
            return result;
        }

        /// <summary>
        /// Makes sure requestedItems/{key} exists and returns the key. Writing the same three values again is
        /// harmless, so two buyers asking at the same moment cannot create duplicates.
        /// </summary>
        public async Task<string> EnsureRequestedItemAsync(string itemName, string serverName, int level, CancellationToken ct = default)
        {
            string key = BuildKey(itemName, serverName, level);
            await _db.PatchAsync($"{RequestedRoot}/{key}", new { itemName, serverName, level }, ct);
            return key;
        }

        // ===================== Requests =====================

        public async Task AddAsync(RequestRecord record, CancellationToken ct = default)
        {
            await _db.PushAsync(Root, record, ct);
        }

        public async Task<List<RequestRecord>> GetAllAsync(CancellationToken ct = default)
        {
            Dictionary<string, RequestRecord>? all = await _db.GetAsync<Dictionary<string, RequestRecord>>(Root, ct);
            var list = new List<RequestRecord>();
            if (all == null)
            {
                return list;
            }
            foreach (KeyValuePair<string, RequestRecord> entry in all)
            {
                entry.Value.Id = entry.Key;
                list.Add(entry.Value);
            }
            return list;
        }

        public async Task<List<RequestRecord>> GetForBuyerAsync(string? buyerId, CancellationToken ct = default)
        {
            return (await GetAllAsync(ct)).Where(r => r.BuyerId == buyerId).ToList();
        }

        /// <summary>True when this buyer already has an OPEN request for this RequestedItem key.</summary>
        public async Task<bool> HasOpenRequestAsync(string? buyerId, string requestedItemKey, CancellationToken ct = default)
        {
            return (await GetAllAsync(ct)).Any(r =>
                r.Status == Request.RequestStatus.OPEN
                && r.BuyerId == buyerId
                && r.RequestedItemKey == requestedItemKey);
        }

        /// <summary>Records that the "item listed" email for this item was sent for this request (W16).</summary>
        public async Task MarkEmailSentAsync(string requestId, int itemId, CancellationToken ct = default)
        {
            await _db.PatchAsync($"{Root}/{requestId}", new
            {
                lastEmailSent = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                lastEmailItemId = itemId
            }, ct);
        }

        /// <summary>The buyer cancels their own OPEN request: its status becomes CLOSED.</summary>
        public async Task<RepoResult> CancelAsync(string requestId, string? buyerId, CancellationToken ct = default)
        {
            RequestRecord? request = await _db.GetAsync<RequestRecord>($"{Root}/{requestId}", ct);
            if (request == null || request.BuyerId != buyerId)
            {
                return new RepoResult(false, "That request was not found.");
            }
            if (request.Status != Request.RequestStatus.OPEN)
            {
                return new RepoResult(false, "That request is already closed.");
            }
            await _db.PatchAsync($"{Root}/{requestId}", new { status = Request.RequestStatus.CLOSED.ToString() }, ct);
            return new RepoResult(true, "Request cancelled.");
        }

        /// <summary>Grouping and key text: trimmed, lower case, inner spaces collapsed ("  Magic  Sword" == "magic sword").</summary>
        public static string Normalise(string? text)
        {
            return Regex.Replace((text ?? string.Empty).Trim(), @"\s+", " ").ToLowerInvariant();
        }
    }
}
