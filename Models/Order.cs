using TibiaMarche_WebApp.Services.Data;

namespace TibiaMarche_WebApp.Models
{
    // PendingPayment -> Paid -> Delivered, or PendingPayment -> Cancelled (buyer cancelled / time ran out),
    // or PendingPayment -> PaymentProblem (payment came too late or an item was lost, needs a refund).
    // Saved by name in orders/{id}/status, Android reads the same names.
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

    // Copy of the item as it was at checkout.
    public class OrderItem
    {
        public int ItemId { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Img { get; set; } = string.Empty;
        public string Server { get; set; } = string.Empty;
        public double Price { get; set; }          // CAD
        public string? DeliverTo { get; set; }

        public string ImageUrl => ItemImages.Url(Img);
    }

    // Same as OrderRecord but with real dates instead of Unix ms, easier to use in the views.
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

        // Currency and rate are locked in at checkout (1 CAD = ExchangeRate of Currency).
        public string Currency { get; set; } = "CAD";
        public double ExchangeRate { get; set; } = 1.0;
        public double TotalCad { get; set; }
        public double Total { get; set; }

        public Dictionary<string, string> Characters { get; set; } = new();   // server -> character
        public List<OrderItem> Items { get; set; } = new();

        public string TotalText => $"{Total:0.00} {Currency}";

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
