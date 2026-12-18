using System.Text.Json;
using System.Text.Json.Serialization;
using TibiaMarche_WebApp.Models;

namespace TibiaMarche_WebApp.Services.Data
{
    /// <summary>
    /// One Item as stored at items/{id} in the Realtime Database.
    ///
    /// A flat record (server is just its name) so the same JSON can be read by the Android app.
    /// Enums are stored by name. Fields this class does not know about (for example ones J adds in
    /// the Add Item card) are kept in <see cref="Extra"/>, so an edit made here never erases them.
    ///
    /// TODO(J): check these field names against docs/data-model.md and change them here if they differ.
    /// </summary>
    public class ItemRecord
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Img { get; set; } = string.Empty;
        public double Price { get; set; }                 // CAD
        public string Server { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public int Level { get; set; }
        public int GoldPaid { get; set; }                 // Admin-only
        public string? DeliverTo { get; set; }

        /// <summary>
        /// The vocations that can use the item, stored as a list of enum names (["KNIGHT","PALADIN"]).
        /// Written by the Android Add Item screen. Empty on older items that only have <see cref="Vocation"/>.
        /// </summary>
        [JsonConverter(typeof(VocationListConverter))]
        public List<Vocation> Vocations { get; set; } = new List<Vocation>();

        /// <summary>
        /// Legacy single vocation. Android still writes it (first selected, or ANY when several) so older
        /// readers keep working. Null when the node does not have it. Use <see cref="EffectiveVocations"/>.
        /// </summary>
        [JsonConverter(typeof(JsonStringEnumConverter))]
        public Vocation? Vocation { get; set; }

        [JsonConverter(typeof(JsonStringEnumConverter))]
        public Status Status { get; set; }

        /// <summary>
        /// Checkout: the buyer (uid) who reserved this item. Set when the item goes Available -> In_Cart for an
        /// order, removed again when the order is cancelled. Not written at all when empty.
        /// </summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? ReservedBy { get; set; }

        /// <summary>Checkout: the order (orders/{id}) this item is reserved for or sold in. Not written when empty.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public int? OrderId { get; set; }

        /// <summary>The vocations to show or filter by: the list, else the legacy single value, else ANY.</summary>
        public IReadOnlyList<Vocation> EffectiveVocations()
        {
            if (Vocations.Count > 0)
            {
                return Vocations;
            }
            if (Vocation.HasValue)
            {
                return new List<Vocation> { Vocation.Value };
            }
            return new List<Vocation> { Models.Vocation.ANY };
        }

        /// <summary>Everything else stored on the node; written back unchanged.</summary>
        [JsonExtensionData]
        public Dictionary<string, JsonElement>? Extra { get; set; }
    }

    /// <summary>
    /// What buyers are waiting for, stored at requestedItems/{key} (W31). One record per item name + server + level;
    /// the key is built by <see cref="RequestRepository.BuildKey"/> so two buyers asking at the same moment share
    /// one record. It holds no list of items: which items match is worked out when needed (RequestMatching).
    /// </summary>
    public class RequestedItemRecord
    {
        /// <summary>The key. Not stored inside the node; filled in when read.</summary>
        [JsonIgnore]
        public string? Id { get; set; }

        public string ItemName { get; set; } = string.Empty;
        public string ServerName { get; set; } = string.Empty;
        public int Level { get; set; }

        [JsonExtensionData]
        public Dictionary<string, JsonElement>? Extra { get; set; }
    }

    /// <summary>
    /// One buyer request as stored at requests/{pushKey} (W31). It points to its RequestedItem by key.
    /// Status is only OPEN or CLOSED (CLOSED = the buyer cancelled); "fulfilled" is worked out from the items
    /// in the store, not stored. CreatedAt and LastEmailSent are Unix milliseconds (UTC) so Android can read
    /// them without date parsing.
    /// </summary>
    public class RequestRecord
    {
        /// <summary>The push key. Not stored inside the node; filled in when read.</summary>
        [JsonIgnore]
        public string? Id { get; set; }

        public string RequestedItemKey { get; set; } = string.Empty;
        public string? BuyerId { get; set; }
        public string? NotifyEmail { get; set; }
        public long CreatedAt { get; set; }

        /// <summary>When the "your item is listed" email was last sent for this request (null = never).</summary>
        public long? LastEmailSent { get; set; }

        /// <summary>The id of the item that email was about, so the same item never emails this request twice.</summary>
        public int? LastEmailItemId { get; set; }

        [JsonConverter(typeof(JsonStringEnumConverter))]
        public Request.RequestStatus Status { get; set; } = Request.RequestStatus.OPEN;

        [JsonExtensionData]
        public Dictionary<string, JsonElement>? Extra { get; set; }
    }

    /// <summary>
    /// What the Add Item page sends to <see cref="ItemRepository.AddAsync"/> (same as Android's ItemRepository.NewItem).
    /// Already checked by the page: the repository only saves it.
    /// </summary>
    public record NewItem(
        string Name,
        string Server,
        int Level,
        int GoldPaid,
        double Price,
        string Img,
        string Description,
        List<Vocation> Vocations,
        string SellerUid);

    /// <summary>
    /// One order as stored at orders/{orderId} (the Android app reads the same node, so keep these names).
    /// Times are Unix milliseconds (UTC), like the rest of the database. Empty optional fields are not written.
    /// </summary>
    public class OrderRecord
    {
        public int OrderId { get; set; }
        public string BuyerId { get; set; } = string.Empty;
        public string BuyerEmail { get; set; } = string.Empty;

        [JsonConverter(typeof(JsonStringEnumConverter))]
        public OrderStatus Status { get; set; } = OrderStatus.PendingPayment;

        public long CreatedAt { get; set; }
        /// <summary>Pay before this time, otherwise the order is cancelled (OrderExpiryService).</summary>
        public long ExpiresAt { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public long? PaidAt { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public long? DeliveredAt { get; set; }
        /// <summary>The admin's uid.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? DeliveredBy { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public long? CancelledAt { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? CancelReason { get; set; }
        /// <summary>The payment's id (later: Stripe's PaymentIntent id; for now "TEST-..." from the simulate button).</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? PaymentId { get; set; }

        /// <summary>W19: the Stripe PaymentIntent made for this order, so reloading the page reuses it instead of creating another.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? PaymentIntentId { get; set; }

        /// <summary>The buyer's currency code, e.g. "USD".</summary>
        public string Currency { get; set; } = "CAD";
        /// <summary>1 CAD = exchangeRate units of currency, fixed at checkout.</summary>
        public double ExchangeRate { get; set; } = 1.0;
        public double TotalCad { get; set; }
        /// <summary>What the buyer pays, in currency, 2 decimals.</summary>
        public double Total { get; set; }

        /// <summary>Server name -> character name, e.g. { "Antica": "Bubble" }.</summary>
        public Dictionary<string, string> Characters { get; set; } = new();

        /// <summary>Item key (items/{key}) -> a copy of the item at checkout.</summary>
        [JsonConverter(typeof(FirebaseMapConverter<OrderItemRecord>))]
        public Dictionary<string, OrderItemRecord> Items { get; set; } = new();

        [JsonExtensionData]
        public Dictionary<string, JsonElement>? Extra { get; set; }
    }

    /// <summary>orders/{id}/items/{itemKey}.</summary>
    public class OrderItemRecord
    {
        public string Name { get; set; } = string.Empty;
        public string Img { get; set; } = string.Empty;
        public string Server { get; set; } = string.Empty;
        public double Price { get; set; }   // CAD

        /// <summary>The character it was delivered to (set by Mark delivered).</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? DeliverTo { get; set; }
    }

    /// <summary>
    /// Reads a Firebase "map" keyed by numbers. Firebase sends {"3": {...}, "7": {...}} as an object, but when the
    /// keys are small numbers in a row ({"1": ..., "2": ...}) it sends an ARRAY instead ([null, {...}, {...}]).
    /// Both become a Dictionary keyed by the number as text. Written back as a normal object.
    /// </summary>
    public class FirebaseMapConverter<T> : JsonConverter<Dictionary<string, T>>
    {
        public override Dictionary<string, T> Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            var result = new Dictionary<string, T>();
            using JsonDocument document = JsonDocument.ParseValue(ref reader);
            JsonElement root = document.RootElement;

            if (root.ValueKind == JsonValueKind.Object)
            {
                foreach (JsonProperty property in root.EnumerateObject())
                {
                    T? value = property.Value.Deserialize<T>(options);
                    if (value != null)
                    {
                        result[property.Name] = value;
                    }
                }
            }
            else if (root.ValueKind == JsonValueKind.Array)
            {
                int index = 0;
                foreach (JsonElement element in root.EnumerateArray())
                {
                    if (element.ValueKind != JsonValueKind.Null)   // the holes in the array
                    {
                        T? value = element.Deserialize<T>(options);
                        if (value != null)
                        {
                            result[index.ToString()] = value;
                        }
                    }
                    index++;
                }
            }
            return result;
        }

        public override void Write(Utf8JsonWriter writer, Dictionary<string, T> value, JsonSerializerOptions options)
        {
            writer.WriteStartObject();
            foreach (KeyValuePair<string, T> pair in value)
            {
                writer.WritePropertyName(pair.Key);
                JsonSerializer.Serialize(writer, pair.Value, options);
            }
            writer.WriteEndObject();
        }
    }

    /// <summary>Outcome of a repository change: a message the page can show.</summary>
    public record RepoResult(bool Ok, string Message);

    /// <summary>Reads and writes a list of Vocation as an array of enum names; unknown names are skipped.</summary>
    public class VocationListConverter : JsonConverter<List<Vocation>>
    {
        public override List<Vocation> Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            List<Vocation> result = new List<Vocation>();
            if (reader.TokenType == JsonTokenType.Null)
            {
                return result;
            }
            if (reader.TokenType == JsonTokenType.String)
            {
                AddIfValid(result, reader.GetString());
                return result;
            }
            if (reader.TokenType != JsonTokenType.StartArray)
            {
                reader.Skip();
                return result;
            }
            while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
            {
                if (reader.TokenType == JsonTokenType.String)
                {
                    AddIfValid(result, reader.GetString());
                }
                else
                {
                    reader.Skip();
                }
            }
            return result;
        }

        public override void Write(Utf8JsonWriter writer, List<Vocation> value, JsonSerializerOptions options)
        {
            writer.WriteStartArray();
            foreach (Vocation v in value)
            {
                writer.WriteStringValue(v.ToString());
            }
            writer.WriteEndArray();
        }

        private static void AddIfValid(List<Vocation> list, string? name)
        {
            if (Enum.TryParse(name, true, out Vocation v) && !list.Contains(v))
            {
                list.Add(v);
            }
        }
    }
}
