using TibiaMarche_WebApp.Services.Data;

namespace TibiaMarche_WebApp.Models
{
    /// <summary>
    /// Where an order is in its life:
    ///   PendingPayment -> Paid -> Delivered
    ///   PendingPayment -> Cancelled        (the buyer cancelled, or the 15 minutes to pay ran out)
    ///   PendingPayment -> PaymentProblem   (money arrived too late or an item was lost: the admin must refund)
    /// Stored by name in orders/{id}/status (the Android app reads the same names).
    /// </summary>
    public enum OrderStatus
    {
        PendingPayment,
        Paid,
        Delivered,
        Cancelled,
        PaymentProblem
    }

    public static class OrderStatusExtensions
    {
        public static string DisplayName(this OrderStatus status)
        {
            return status switch
            {
                OrderStatus.PendingPayment => "Waiting for payment",
                OrderStatus.Paid => "Paid, waiting for delivery",
                OrderStatus.Delivered => "Delivered",
                OrderStatus.Cancelled => "Cancelled",
                OrderStatus.PaymentProblem => "Payment problem (refund)",
                _ => status.ToString()
            };
        }
    }

    /// <summary>One item inside an order (a copy of the item as it was at checkout).</summary>
    public class OrderItem
    {
        public int ItemId { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Img { get; set; } = string.Empty;
        public string Server { get; set; } = string.Empty;
        public double Price { get; set; }          // CAD
        public string? DeliverTo { get; set; }     // the character it was delivered to

        public string ImageUrl => ItemImages.Url(Img);
    }

    /// <summary>
    /// An order, ready for the pages. The data in Firebase (orders/{id}) is <see cref="OrderRecord"/>; this class
    /// has the same fields but with real dates instead of Unix milliseconds, so the views stay simple.
    /// Build one with <see cref="FromRecord"/>.
    /// </summary>
    public class Order
    {
        public int Id { get; set; }
        public string BuyerId { get; set; } = string.Empty;
        public string BuyerEmail { get; set; } = string.Empty;
        public OrderStatus Status { get; set; }

        public DateTimeOffset CreatedAt { get; set; }
        public DateTimeOffset ExpiresAt { get; set; }
        public DateTimeOffset? PaidAt { get; set; }
        public DateTimeOffset? DeliveredAt { get; set; }
        public string? DeliveredBy { get; set; }
        public DateTimeOffset? CancelledAt { get; set; }
        public string? CancelReason { get; set; }
        public string? PaymentId { get; set; }

        /// <summary>The buyer's currency code ("USD"), fixed at checkout.</summary>
        public string Currency { get; set; } = "CAD";
        /// <summary>1 CAD = ExchangeRate units of Currency, fixed at checkout.</summary>
        public double ExchangeRate { get; set; } = 1.0;
        public double TotalCad { get; set; }
        /// <summary>What the buyer pays, in <see cref="Currency"/>.</summary>
        public double Total { get; set; }

        /// <summary>Server name -> the buyer's character on that server.</summary>
        public Dictionary<string, string> Characters { get; set; } = new();
        public List<OrderItem> Items { get; set; } = new();

        public bool IsAllDelivered() => Status == OrderStatus.Delivered;

        /// <summary>"12.34 USD": the total as the buyer pays it.</summary>
        public string TotalText => $"{Total:0.00} {Currency}";

        /// <summary>The character for an item's server ("" when there is none).</summary>
        public string CharacterFor(string server)
        {
            foreach (KeyValuePair<string, string> pair in Characters)
            {
                if (string.Equals(pair.Key, server, StringComparison.OrdinalIgnoreCase))
                {
                    return pair.Value;
                }
            }
            return string.Empty;
        }

        public static Order FromRecord(OrderRecord record)
        {
            return new Order
            {
                Id = record.OrderId,
                BuyerId = record.BuyerId,
                BuyerEmail = record.BuyerEmail,
                Status = record.Status,
                CreatedAt = FromMs(record.CreatedAt),
                ExpiresAt = FromMs(record.ExpiresAt),
                PaidAt = record.PaidAt.HasValue ? FromMs(record.PaidAt.Value) : null,
                DeliveredAt = record.DeliveredAt.HasValue ? FromMs(record.DeliveredAt.Value) : null,
                DeliveredBy = record.DeliveredBy,
                CancelledAt = record.CancelledAt.HasValue ? FromMs(record.CancelledAt.Value) : null,
                CancelReason = record.CancelReason,
                PaymentId = record.PaymentId,
                Currency = record.Currency,
                ExchangeRate = record.ExchangeRate,
                TotalCad = record.TotalCad,
                Total = record.Total,
                Characters = new Dictionary<string, string>(record.Characters),
                Items = record.Items
                    .Select(pair => new OrderItem
                    {
                        ItemId = int.TryParse(pair.Key, out int id) ? id : 0,
                        Name = pair.Value.Name,
                        Img = pair.Value.Img,
                        Server = pair.Value.Server,
                        Price = pair.Value.Price,
                        DeliverTo = pair.Value.DeliverTo
                    })
                    .OrderBy(i => i.Server, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(i => i.Name, StringComparer.OrdinalIgnoreCase)
                    .ToList()
            };
        }

        private static DateTimeOffset FromMs(long ms) => DateTimeOffset.FromUnixTimeMilliseconds(ms);
    }
}
