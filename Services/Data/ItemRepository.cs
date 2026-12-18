using System.Text.Json;
using TibiaMarche_WebApp.Services.Firebase;

namespace TibiaMarche_WebApp.Services.Data
{
    /// <summary>
    /// Reads and changes Items at items/{id} in the Realtime Database.
    ///
    /// Every change goes through <see cref="UpdateAsync"/> / <see cref="DeleteAsync"/>: read the Item with
    /// its ETag, check its current status, then write only if nobody changed it in between (the
    /// REST equivalent of a transaction). This is what stops an Item from being edited or deleted
    /// in the instant a buyer adds it to a cart.
    ///
    /// TODO(J): J's Catalog/Cart cards must use the same conditional write (PutIfMatchAsync) when they
    /// change an Item's status, otherwise this protection only works one way.
    /// </summary>
    public class ItemRepository
    {
        private const string Root = "items";
        private const int MaxAttempts = 5;
        private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

        private readonly RealtimeDatabaseClient _db;

        public ItemRepository(RealtimeDatabaseClient db)
        {
            _db = db;
        }

        public bool IsConfigured => _db.IsConfigured;

        /// <summary>All Items. Firebase answers an object keyed by id, or an array when the ids are 0,1,2...; both are handled.</summary>
        public async Task<List<ItemRecord>> GetAllAsync(CancellationToken ct = default)
        {
            JsonElement root = await _db.GetAsync<JsonElement>(Root, ct);
            var items = new List<ItemRecord>();

            if (root.ValueKind == JsonValueKind.Object)
            {
                foreach (JsonProperty property in root.EnumerateObject())
                {
                    AddItem(items, property.Value, property.Name);
                }
            }
            else if (root.ValueKind == JsonValueKind.Array)
            {
                int index = 0;
                foreach (JsonElement element in root.EnumerateArray())
                {
                    AddItem(items, element, index.ToString());
                    index++;
                }
            }
            return items;
        }

        public async Task<ItemRecord?> GetAsync(int id, CancellationToken ct = default)
        {
            return await _db.GetAsync<ItemRecord>($"{Root}/{id}", ct);
        }

        /// <summary>
        /// Changes one Item. <paramref name="change"/> receives the current Item and returns an error message
        /// (nothing is written) or null after modifying it. Retries when the Item changed during the call.
        /// </summary>
        public async Task<RepoResult> UpdateAsync(int id, Func<ItemRecord, string?> change, string okMessage, CancellationToken ct = default)
        {
            string path = $"{Root}/{id}";
            for (int attempt = 0; attempt < MaxAttempts; attempt++)
            {
                (ItemRecord? item, string? etag) = await _db.GetWithETagAsync<ItemRecord>(path, ct);
                if (item == null || etag == null)
                {
                    return new RepoResult(false, "That item no longer exists.");
                }

                string? error = change(item);
                if (error != null)
                {
                    return new RepoResult(false, error);
                }
                if (await _db.PutIfMatchAsync(path, item, etag, ct))
                {
                    return new RepoResult(true, okMessage);
                }
                // Someone changed it between the read and the write: loop and check again.
            }
            return new RepoResult(false, "The item kept changing while saving. Please try again.");
        }

        /// <summary>Deletes one Item if <paramref name="check"/> (run on the current Item) returns null.</summary>
        public async Task<RepoResult> DeleteAsync(int id, Func<ItemRecord, string?> check, string okMessage, CancellationToken ct = default)
        {
            string path = $"{Root}/{id}";
            for (int attempt = 0; attempt < MaxAttempts; attempt++)
            {
                (ItemRecord? item, string? etag) = await _db.GetWithETagAsync<ItemRecord>(path, ct);
                if (item == null || etag == null)
                {
                    return new RepoResult(false, "That item no longer exists.");
                }

                string? error = check(item);
                if (error != null)
                {
                    return new RepoResult(false, error);
                }
                if (await _db.DeleteIfMatchAsync(path, etag, ct))
                {
                    return new RepoResult(true, okMessage);
                }
            }
            return new RepoResult(false, "The item kept changing while deleting. Please try again.");
        }

        // ===================== Add Item (same as Android's ItemRepository.add) =====================

        private const string CounterPath = "meta/nextItemId";

        /// <summary>
        /// Adds a new item as items/{n} with status Available and returns it (null when nothing was saved).
        ///
        /// How the new id n is chosen (the same steps as the Android app, so both apps never pick the same id):
        ///  1. Read every key in items/ and find the highest whole-number id (an older item may have been added
        ///     without the counter).
        ///  2. Set meta/nextItemId to max(counter, highest) + 1 with a conditional write (ETag). If someone else
        ///     changed the counter at the same moment, read it again and retry.
        ///  3. Write items/{n} only if that node is still empty (conditional write on the empty node's ETag).
        ///
        /// The fields written are EXACTLY the ones Android writes, so both apps read the same items.
        /// </summary>
        public async Task<(RepoResult Result, ItemRecord? Item)> AddAsync(NewItem newItem, CancellationToken ct = default)
        {
            // Step 1: the highest whole-number id already used.
            long highest = await GetHighestIdAsync(ct);

            // Step 2: take the next number from the counter.
            long? id = await TakeNextIdAsync(highest, ct);
            if (id == null)
            {
                return (new RepoResult(false, "The item number kept changing while saving. Please try again."), null);
            }

            // Step 3: write the item, but only if items/{id} does not exist yet.
            string path = $"{Root}/{id}";
            (JsonElement existing, string? etag) = await _db.GetWithETagAsync<JsonElement>(path, ct);
            if (existing.ValueKind != JsonValueKind.Undefined || etag == null)
            {
                return (new RepoResult(false, "That item number was just taken. Please press Save again."), null);
            }

            // Same names and values as Android's writeNew(): a Dictionary keeps the field names exactly as typed here.
            double price = Math.Round(newItem.Price, 2);
            List<string> vocationNames = newItem.Vocations.Select(v => v.ToString()).ToList();
            // Old single field for readers that only know one vocation: the name when there is exactly one, else ANY.
            string single = newItem.Vocations.Count == 1 ? newItem.Vocations[0].ToString() : Models.Vocation.ANY.ToString();

            var values = new Dictionary<string, object>
            {
                ["id"] = id.Value,
                ["name"] = newItem.Name,
                ["img"] = newItem.Img,
                ["price"] = price,
                ["server"] = newItem.Server,
                ["description"] = newItem.Description,
                ["level"] = newItem.Level,
                ["goldPaid"] = newItem.GoldPaid,
                ["vocations"] = vocationNames,
                ["vocation"] = single,
                ["status"] = Models.Status.Available.ToString(),
                ["sellerUid"] = newItem.SellerUid
            };

            if (!await _db.PutIfMatchAsync(path, values, etag, ct))
            {
                return (new RepoResult(false, "That item number was just taken. Please press Save again."), null);
            }

            // The saved item as an ItemRecord, so the page can pass it on (for example to the request emails).
            var saved = new ItemRecord
            {
                Id = (int)id.Value,
                Name = newItem.Name,
                Img = newItem.Img,
                Price = price,
                Server = newItem.Server,
                Description = newItem.Description,
                Level = newItem.Level,
                GoldPaid = newItem.GoldPaid,
                Vocations = newItem.Vocations.ToList(),
                Vocation = Enum.Parse<Models.Vocation>(single),
                Status = Models.Status.Available
            };
            return (new RepoResult(true, "Item added."), saved);
        }

        /// <summary>The highest whole-number key in items/ (0 when there are none). Other keys are ignored.</summary>
        private async Task<long> GetHighestIdAsync(CancellationToken ct)
        {
            JsonElement root = await _db.GetAsync<JsonElement>(Root, ct);
            long highest = 0;

            if (root.ValueKind == JsonValueKind.Object)
            {
                foreach (JsonProperty property in root.EnumerateObject())
                {
                    if (long.TryParse(property.Name, out long key))
                    {
                        highest = Math.Max(highest, key);
                    }
                }
            }
            else if (root.ValueKind == JsonValueKind.Array)
            {
                // Firebase sends an array when the keys are 0,1,2...: the last index is the highest key.
                highest = Math.Max(0, root.GetArrayLength() - 1);
            }
            return highest;
        }

        /// <summary>
        /// Moves meta/nextItemId to max(counter, highest) + 1 and returns that number, or null when the
        /// counter kept changing. Same as Android's takeNextId(), with an ETag instead of a transaction.
        /// </summary>
        private async Task<long?> TakeNextIdAsync(long highest, CancellationToken ct)
        {
            for (int attempt = 0; attempt < MaxAttempts; attempt++)
            {
                (long? current, string? etag) = await _db.GetWithETagAsync<long?>(CounterPath, ct);
                if (etag == null)
                {
                    return null;
                }

                long next = Math.Max(current ?? 0, highest) + 1;
                if (next > int.MaxValue)
                {
                    return null;   // the website keeps ids as 32-bit numbers
                }
                if (await _db.PutIfMatchAsync(CounterPath, next, etag, ct))
                {
                    return next;
                }
                // Someone else took a number at the same moment: read the counter again.
            }
            return null;
        }

        private static void AddItem(List<ItemRecord> items, JsonElement element, string key)
        {
            if (element.ValueKind != JsonValueKind.Object)
            {
                return;   // the null hole at index 0 of an array
            }
            ItemRecord? item = element.Deserialize<ItemRecord>(JsonOptions);
            if (item == null)
            {
                return;
            }
            if (item.Id == 0 && int.TryParse(key, out int parsed))
            {
                item.Id = parsed;
            }
            items.Add(item);
        }
    }
}
