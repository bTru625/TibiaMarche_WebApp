namespace TibiaMarche_WebApp.Models.ViewModels
{
    /// <summary>One item card on the store page or one row in the cart, ready to show.</summary>
    public class StoreItemViewModel
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        /// <summary>Picture address from ItemImages.Url ("/images/items/xxx.gif", a full link, or the placeholder).</summary>
        public string ImageUrl { get; set; } = string.Empty;
        /// <summary>The server as buyers see it: "Nociva (Open PvP)".</summary>
        public string Server { get; set; } = string.Empty;
        /// <summary>The price in the buyer's currency, for example "12.34 USD".</summary>
        public string Price { get; set; } = string.Empty;
        /// <summary>True when this item is already in the signed-in buyer's cart.</summary>
        public bool InCart { get; set; }
    }

    /// <summary>The store page (Home/Index): every Available item.</summary>
    public class StoreViewModel
    {
        public List<StoreItemViewModel> Items { get; set; } = new();
        public bool DatabaseConfigured { get; set; }
        /// <summary>True for a signed-in buyer; false for a visitor (who is sent to Login by "Add to cart").</summary>
        public bool IsBuyer { get; set; }
        public Currency Currency { get; set; } = Currency.CAD;
    }

    /// <summary>The cart page (Cart/Index).</summary>
    public class CartViewModel
    {
        public List<StoreItemViewModel> Items { get; set; } = new();
        /// <summary>The total in the buyer's currency, for example "45.10 USD".</summary>
        public string Total { get; set; } = string.Empty;
        public bool DatabaseConfigured { get; set; }
        /// <summary>True when Firebase could not be read.</summary>
        public bool Failed { get; set; }
    }
}
