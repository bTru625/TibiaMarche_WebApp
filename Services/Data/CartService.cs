using System.Text.Json;
using TibiaMarche_WebApp.Models;
using TibiaMarche_WebApp.Services.Auth;
using TibiaMarche_WebApp.Services.Firebase;

namespace TibiaMarche_WebApp.Services.Data
{
    // Buyer's cart at users/{uid}/cart/{itemId} = true, same path as Android so both apps share it.
    // Adding doesn't change the item's status, it stays Available (like Android).
    // The uid always comes from the logged-in user, never the form: the service account skips the Firebase rules.
    // Scoped, so the cart is read once per request even if the page and navbar both ask for it.
    public class CartService
    {
        private readonly RealtimeDatabaseClient _db;
        private readonly ItemRepository _items;
        private readonly ICurrentUser _user;
        private readonly ILogger<CartService> _logger;

        private CartContents? _cached;

        public CartService(RealtimeDatabaseClient db, ItemRepository items, ICurrentUser user, ILogger<CartService> logger)
        {
            _db = db;
            _items = items;
            _user = user;
            _logger = logger;
        }

        // Only logged-in buyers have a cart (not visitors or the admin).
        public bool HasCart => _user.IsAuthenticated && !_user.IsAdmin && !string.IsNullOrEmpty(_user.Uid) && _db.IsConfigured;

        // Also drops items that are gone or not Available anymore (names go in RemovedNames so we can tell the buyer).
        // Doesn't throw, if Firebase fails the cart just shows as empty.
        public async Task<CartContents> GetCartAsync()
        {
            if (_cached != null)
            {
                return _cached;
            }

            var contents = new CartContents();
            if (!HasCart)
            {
                _cached = contents;
                return contents;
            }

            try
            {
                List<int> keys = await GetKeysAsync();
                if (keys.Count > 0)
                {
                    Dictionary<int, ItemRecord> allItems = new Dictionary<int, ItemRecord>();
                    foreach (ItemRecord item in await _items.GetAllAsync())
                    {
                        allItems[item.Id] = item;
                    }

                    foreach (int key in keys)
                    {
                        if (allItems.TryGetValue(key, out ItemRecord? item) && item.Status == Status.Available)
                        {
                            contents.Items.Add(item);
                        }
                        else if (item != null && item.Status == Status.In_Cart && item.ReservedBy == _user.Uid)
                        {
                            // Reserved by this buyer's pending order: keep it but hide it.
                            // It comes back if the order is cancelled, MarkPaidAsync removes it once paid.
                            continue;
                        }
                        else
                        {
                            // Sold or deleted, Android does the same.
                            await _db.DeleteAsync(CartPath(key));
                            contents.RemovedNames.Add(item?.Name ?? "An item");
                        }
                    }
                }
            }
            catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException or JsonException)
            {
                _logger.LogError(ex, "Reading the cart failed");
                contents.Failed = true;
            }

            _cached = contents;
            return contents;
        }

        public async Task<bool> ContainsAsync(int itemId)
        {
            return HasCart && (await GetKeysAsync()).Contains(itemId);
        }

        public async Task AddAsync(int itemId)
        {
            await _db.PutAsync(CartPath(itemId), true);
            _cached = null;
        }

        public async Task RemoveAsync(int itemId)
        {
            await _db.DeleteAsync(CartPath(itemId));
            _cached = null;
        }

        private string CartPath(int itemId)
        {
            if (!HasCart)
            {
                throw new InvalidOperationException("Only a signed-in buyer has a cart.");
            }
            return $"users/{_user.Uid}/cart/{itemId}";
        }

        // Firebase usually sends {"3": true, "7": true}, but with small number keys it can send [null, null, null, true].
        private async Task<List<int>> GetKeysAsync()
        {
            JsonElement cart = await _db.GetAsync<JsonElement>($"users/{_user.Uid}/cart");
            var keys = new List<int>();

            if (cart.ValueKind == JsonValueKind.Object)
            {
                foreach (JsonProperty entry in cart.EnumerateObject())
                {
                    if (entry.Value.ValueKind == JsonValueKind.True && int.TryParse(entry.Name, out int id))
                    {
                        keys.Add(id);
                    }
                }
            }
            else if (cart.ValueKind == JsonValueKind.Array)
            {
                int index = 0;
                foreach (JsonElement entry in cart.EnumerateArray())
                {
                    if (entry.ValueKind == JsonValueKind.True)
                    {
                        keys.Add(index);
                    }
                    index++;
                }
            }
            return keys;
        }
    }

    public class CartContents
    {
        public List<ItemRecord> Items { get; } = new List<ItemRecord>();
        public List<string> RemovedNames { get; } = new List<string>();
        public bool Failed { get; set; }
    }
}
