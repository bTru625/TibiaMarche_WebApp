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

        // uid of the buyer who reserved it at checkout. Cleared if the order is cancelled.
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? ReservedBy { get; set; }

        // Order it's reserved for or sold in.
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

    // Input for ItemRepository.AddAsync, already validated by the controller.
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

    // orders/{orderId}. Android reads this too, so don't rename fields. Times are Unix ms (UTC).
    public class OrderRecord
    {
        public int OrderId { get; set; }
        public string BuyerId { get; set; } = string.Empty;
        public string BuyerEmail { get; set; } = string.Empty;

        [JsonConverter(typeof(JsonStringEnumConverter))]
        public OrderStatus Status { get; set; } = OrderStatus.PendingPayment;

        public long CreatedAt { get; set; }
        // OrderExpiryService cancels it after this.
        public long ExpiresAt { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public long? PaidAt { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public long? DeliveredAt { get; set; }
        // admin uid
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? DeliveredBy { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public long? CancelledAt { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? CancelReason { get; set; }
        /// <summary>The payment's id (Stripe's PaymentIntent id).</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? PaymentId { get; set; }

        /// <summary>W19: the Stripe PaymentIntent made for this order, so reloading the page reuses it instead of creating another.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? PaymentIntentId { get; set; }

        // e.g. "USD"
        public string Currency { get; set; } = "CAD";
        // 1 CAD = ExchangeRate currency, locked at checkout
        public double ExchangeRate { get; set; } = 1.0;
        public double TotalCad { get; set; }
        // in Currency
        public double Total { get; set; }

        // server -> character, e.g. { "Antica": "Bubble" }
        public Dictionary<string, string> Characters { get; set; } = new();

        // item key -> copy of the item at checkout
        [JsonConverter(typeof(FirebaseMapConverter<OrderItemRecord>))]
        public Dictionary<string, OrderItemRecord> Items { get; set; } = new();

        [JsonExtensionData]
        public Dictionary<string, JsonElement>? Extra { get; set; }
    }

    public class OrderItemRecord
    {
        public string Name { get; set; } = string.Empty;
        public string Img { get; set; } = string.Empty;
        public string Server { get; set; } = string.Empty;
        public double Price { get; set; }   // CAD

        // set by Mark delivered
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? DeliverTo { get; set; }
    }

    // Firebase turns maps with small sequential number keys into arrays ([null, {...}, {...}]),
    // so accept both shapes and always give back a Dictionary.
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
