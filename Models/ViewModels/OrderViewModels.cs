namespace TibiaMarche_WebApp.Models.ViewModels
{
    /// <summary>One server on the Checkout page: its items and the box for the character name.</summary>
    public class CheckoutServerGroup
    {
        /// <summary>The plain server name ("Antica"): the key of the character box.</summary>
        public string Server { get; set; } = string.Empty;
        /// <summary>"Antica (Open PvP)".</summary>
        public string DisplayName { get; set; } = string.Empty;
        public List<StoreItemViewModel> Items { get; set; } = new();
        /// <summary>What the buyer typed (kept after an error).</summary>
        public string Character { get; set; } = string.Empty;
        /// <summary>The problem with that character, shown next to its box.</summary>
        public string? Error { get; set; }
    }

    public class CheckoutViewModel
    {
        public List<CheckoutServerGroup> Groups { get; set; } = new();
        /// <summary>"12.34 USD".</summary>
        public string Total { get; set; } = string.Empty;
        public int MinutesToPay { get; set; }
    }

    /// <summary>The form on the Checkout page: server name -> character name (inputs named Characters[Antica]).</summary>
    public class CheckoutInput
    {
        public Dictionary<string, string> Characters { get; set; } = new();
    }

    public class OrderDetailsViewModel
    {
        public Order Order { get; set; } = null!;
        /// <summary>True only in Development: shows the "Simulate payment (test)" button.</summary>
        public bool CanSimulatePayment { get; set; }
    }

    public class DeliveriesViewModel
    {
        public bool DatabaseConfigured { get; set; }
        /// <summary>Paid orders waiting for delivery, oldest first.</summary>
        public List<Order> ToDeliver { get; set; } = new();
        /// <summary>Money taken but the sale failed: the admin must refund.</summary>
        public List<Order> NeedRefund { get; set; } = new();
        /// <summary>The last 20 delivered orders, newest first.</summary>
        public List<Order> RecentlyDelivered { get; set; } = new();
    }
}
