using System.Text.Json;
using TibiaMarche_WebApp.Services.Firebase;

namespace TibiaMarche_WebApp.Services.Data
{
    // Just reads/writes orders/{id}. The rules are in OrderService.
    // Updates use the ETag so a payment and a cancel can't both win on the same order (like ItemRepository).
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

        // Firebase can send this as an object or as an array (when the ids are 1,2,3...).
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

        // Gets a new id from meta/nextOrderId and only writes if orders/{id} is still empty.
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
                    continue;   // already taken, try the next number
                }

                order.OrderId = id.Value;
                if (await _db.PutIfMatchAsync(path, order, etag, ct))
                {
                    return true;
                }
            }
            return false;
        }

        // change() edits the order and returns null, or returns an error message and nothing gets saved.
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
                // Changed by someone else in the meantime, read it again.
            }
            return new RepoResult(false, "The order kept changing. Please try again.");
        }

        // Only used to roll back a checkout that failed right after creating the order.
        public Task DeleteAsync(int orderId, CancellationToken ct = default)
        {
            return _db.DeleteAsync($"{Root}/{orderId}", ct);
        }

        private static void AddOrder(List<OrderRecord> orders, JsonElement element, string key)
        {
            if (element.ValueKind != JsonValueKind.Object)
            {
                return;   // empty slots in the array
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
