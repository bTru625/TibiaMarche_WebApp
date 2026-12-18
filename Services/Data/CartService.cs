using System.Text.Json;
using TibiaMarche_WebApp.Models;
using TibiaMarche_WebApp.Services.Auth;
using TibiaMarche_WebApp.Services.Firebase;

namespace TibiaMarche_WebApp.Services.Data
{
    /// <summary>
    /// The signed-in buyer's cart, stored in Firebase at users/{uid}/cart/{itemKey} = true.
    /// The Android app uses EXACTLY the same path and value, so the cart is shared between the phone
    /// and the website. The item key is the item's id (items/{id}).
    ///
    /// Adding to the cart does NOT change the item's status (it stays Available), same as Android.
    ///
    /// SECURITY: the uid always comes from the signed-in user (ICurrentUser, read from the login cookie),
    /// never from a form or the URL. This server talks to Firebase with a service account, which
    /// ignores the database rules, so this check in code is the only protection.
    ///
    /// Registered as SCOPED (one per web request): the cart is read from Firebase at most once per
    /// request, even though the store page, the cart page and the navbar count all ask for it.
    /// </summary>
    public class CartService
    {
        private readonly RealtimeDatabaseClient _db;
        private readonly ItemRepository _items;
        private readonly ICurrentUser _user;
        private readonly ILogger<CartService> _logger;

        // The cart as read during this request (null = not read yet).
        private CartContents? _cached;

        public CartService(RealtimeDatabaseClient db, ItemRepository items, ICurrentUser user, ILogger<CartService> logger)
        {
            _db = db;
            _items = items;
            _user = user;
            _logger = logger;
        }

        /// <summary>True when a buyer (not a visitor, not the admin) is signed in, so a cart exists.</summary>
        public bool HasCart => _user.IsAuthenticated && !_user.IsAdmin && !string.IsNullOrEmpty(_user.Uid) && _db.IsConfigured;

        /// <summary>
        /// Reads the buyer's cart and the items in it. Every time it is read, items that no longer exist
        /// or are no longer Available (sold, on hold, in maintenance...) are removed from the cart; their
        /// names are in <see cref="CartContents.RemovedNames"/> so the page can tell the buyer.
        /// Never throws: when Firebase can't be reached the cart is shown as empty.
        /// </summary>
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
                    // One read of all items, then look each cart key up in it.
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
                            // Reserved by THIS buyer's own order (waiting for payment): keep it in the cart but do
                            // not list it. If the order is cancelled it shows up again; once paid,
                            // OrderService.MarkPaidAsync removes it from the cart.
                            continue;
                        }
                        else
                        {
                            // Gone or not Available any more: take it out of the cart (same rule as Android).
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

        /// <summary>True when this item is already in the buyer's cart (reads Firebase, no clean-up).</summary>
        public async Task<bool> ContainsAsync(int itemId)
        {
            return HasCart && (await GetKeysAsync()).Contains(itemId);
        }

        /// <summary>Saves users/{uid}/cart/{itemId} = true.</summary>
        public async Task AddAsync(int itemId)
        {
            await _db.PutAsync(CartPath(itemId), true);
            _cached = null;   // the cart changed: read it again next time
        }

        /// <summary>Deletes users/{uid}/cart/{itemId}.</summary>
        public async Task RemoveAsync(int itemId)
        {
            await _db.DeleteAsync(CartPath(itemId));
            _cached = null;
        }

        // users/{uid}/cart/{itemId}, always with the signed-in buyer's uid.
        private string CartPath(int itemId)
        {
            if (!HasCart)
            {
                throw new InvalidOperationException("Only a signed-in buyer has a cart.");
            }
            return $"users/{_user.Uid}/cart/{itemId}";
        }

        /// <summary>
        /// The item keys in users/{uid}/cart. Firebase answers an object ({"3": true, "7": true}), but when
        /// the keys are small numbers it may answer an array instead ([null, null, null, true]): both are handled.
        /// </summary>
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

    /// <summary>What <see cref="CartService.GetCartAsync"/> found.</summary>
    public class CartContents
    {
        /// <summary>The items in the cart, all Available.</summary>
        public List<ItemRecord> Items { get; } = new List<ItemRecord>();

        /// <summary>Names of the items just taken out because they are gone or no longer Available.</summary>
        public List<string> RemovedNames { get; } = new List<string>();

        /// <summary>True when Firebase could not be read (the cart is shown as empty).</summary>
        public bool Failed { get; set; }
    }
}
