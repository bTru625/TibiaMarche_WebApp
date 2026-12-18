using System.Text.Json;
using TibiaMarche_WebApp.Services.Firebase;

namespace TibiaMarche_WebApp.Services.Data
{
    /// <summary>
    /// Reads and writes orders at orders/{orderId} in the Realtime Database. Only reading and saving lives here;
    /// the rules (who may cancel, what happens to the items...) are in <see cref="OrderService"/>.
    ///
    /// Every change goes through <see cref="UpdateAsync"/>: read the order with its ETag, change it, and write it
    /// back only if nobody changed it in between (same as ItemRepository.UpdateAsync). That is what stops, for
    /// example, a payment and a cancel from both "winning" on the same order.
    /// </summary>
    public class OrderRepository
    {
        private const string Root = "orders";
        private const string CounterPath = "meta/nextOrderId";
        private const int MaxAttempts = 5;
        private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

        private readonly RealtimeDatabaseClient _db;

        public OrderRepository(RealtimeDatabaseClient db)
        {
            _db = db;
        }

        public bool IsConfigured => _db.IsConfigured;

        public async Task<OrderRecord?> GetAsync(int orderId, CancellationToken ct = default)
        {
            OrderRecord? order = await _db.GetAsync<OrderRecord>($"{Root}/{orderId}", ct);
            if (order != null && order.OrderId == 0)
            {
                order.OrderId = orderId;
            }
            return order;
        }

        /// <summary>Every order. Firebase answers an object keyed by id, or an array when the ids are 1,2,3...; both are handled.</summary>
        public async Task<List<OrderRecord>> GetAllAsync(CancellationToken ct = default)
        {
            JsonElement root = await _db.GetAsync<JsonElement>(Root, ct);
            var orders = new List<OrderRecord>();

            if (root.ValueKind == JsonValueKind.Object)
            {
                foreach (JsonProperty property in root.EnumerateObject())
                {
                    AddOrder(orders, property.Value, property.Name);
                }
            }
            else if (root.ValueKind == JsonValueKind.Array)
            {
                int index = 0;
                foreach (JsonElement element in root.EnumerateArray())
                {
                    AddOrder(orders, element, index.ToString());
                    index++;
                }
            }
            return orders;
        }

        /// <summary>
        /// Saves a NEW order: takes the next number from meta/nextOrderId, puts it in order.OrderId and writes
        /// orders/{id} only if that node is still empty. Returns false when nothing could be saved.
        /// </summary>
        public async Task<bool> CreateAsync(OrderRecord order, CancellationToken ct = default)
        {
            for (int attempt = 0; attempt < MaxAttempts; attempt++)
            {
                int? id = await IdCounter.TakeNextAsync(_db, Root, CounterPath, ct);
                if (id == null)
                {
                    return false;
                }

                string path = $"{Root}/{id}";
                (JsonElement existing, string? etag) = await _db.GetWithETagAsync<JsonElement>(path, ct);
                if (existing.ValueKind != JsonValueKind.Undefined || etag == null)
                {
                    continue;   // that number is already used: take the next one
                }

                order.OrderId = id.Value;
                if (await _db.PutIfMatchAsync(path, order, etag, ct))
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// Changes one order. <paramref name="change"/> receives the order as it is right now and returns an error
        /// message (nothing is written) or null after changing it. Retries when the order changed during the call.
        /// </summary>
        public async Task<RepoResult> UpdateAsync(int orderId, Func<OrderRecord, string?> change, string okMessage, CancellationToken ct = default)
        {
            string path = $"{Root}/{orderId}";
            for (int attempt = 0; attempt < MaxAttempts; attempt++)
            {
                (OrderRecord? order, string? etag) = await _db.GetWithETagAsync<OrderRecord>(path, ct);
                if (order == null || etag == null)
                {
                    return new RepoResult(false, "That order was not found.");
                }
                if (order.OrderId == 0)
                {
                    order.OrderId = orderId;
                }

                string? error = change(order);
                if (error != null)
                {
                    return new RepoResult(false, error);
                }
                if (await _db.PutIfMatchAsync(path, order, etag, ct))
                {
                    return new RepoResult(true, okMessage);
                }
                // Someone changed it between the read and the write: loop and check again.
            }
            return new RepoResult(false, "The order kept changing. Please try again.");
        }

        /// <summary>Removes an order. Only used to undo a checkout that failed a moment after the order was created.</summary>
        public Task DeleteAsync(int orderId, CancellationToken ct = default)
        {
            return _db.DeleteAsync($"{Root}/{orderId}", ct);
        }

        private static void AddOrder(List<OrderRecord> orders, JsonElement element, string key)
        {
            if (element.ValueKind != JsonValueKind.Object)
            {
                return;   // the null holes of an array
            }
            OrderRecord? order = element.Deserialize<OrderRecord>(JsonOptions);
            if (order == null)
            {
                return;
            }
            if (order.OrderId == 0 && int.TryParse(key, out int parsed))
            {
                order.OrderId = parsed;
            }
            orders.Add(order);
        }
    }
}
