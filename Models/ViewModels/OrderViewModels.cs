namespace TibiaMarche_WebApp.Models.ViewModels
{
    // One server on the checkout page, with its items and the character name box.
    public class CheckoutServerGroup
    {
        public string Server { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;   // "Antica (Open PvP)"
        public List<StoreItemViewModel> Items { get; set; } = new();
        public string Character { get; set; } = string.Empty;
        public string? Error { get; set; }
    }

    public class CheckoutViewModel
    {
        public List<CheckoutServerGroup> Groups { get; set; } = new();
        public string Total { get; set; } = string.Empty;
        public int MinutesToPay { get; set; }
    }

    // Inputs are named Characters[Antica], so this binds server name -> character name.
    public class CheckoutInput
    {
        public Dictionary<string, string> Characters { get; set; } = new();
    }

    public class OrderDetailsViewModel
    {
        public Order Order { get; set; } = null!;
    }

    public class DeliveriesViewModel
    {
        public bool DatabaseConfigured { get; set; }
        public List<Order> ToDeliver { get; set; } = new();
        public List<Order> NeedRefund { get; set; } = new();          // paid but the sale failed
        public List<Order> RecentlyDelivered { get; set; } = new();
    }
}
