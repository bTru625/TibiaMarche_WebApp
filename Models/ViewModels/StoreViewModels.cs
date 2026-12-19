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

        // ----- Used only by the store filters (written on the card as data- attributes, not shown) -----

        /// <summary>Vocation words in lower case, "knight druid", or "any" when every vocation can use it.</summary>
        public string VocationKeys { get; set; } = "any";
        /// <summary>The server's PvP type as the enum name ("OPEN_PVP"); empty when the server is not on the list.</summary>
        public string PvpType { get; set; } = string.Empty;
        /// <summary>The plain server name ("Nociva").</summary>
        public string ServerName { get; set; } = string.Empty;
        /// <summary>Required level; 0 means no level.</summary>
        public int Level { get; set; }
        /// <summary>The price as a number in the buyer's currency (the same amount as <see cref="Price"/>).</summary>
        public double PriceValue { get; set; }
    }

    /// <summary>
    /// One checkbox in the store filter panel, e.g. Value "knight", Label "Knight", Count 12 → "Knight (12)".
    /// Level ranges also carry Min/Max so the script knows which levels the box covers.
    /// </summary>
    public class StoreFilterOption
    {
        /// <summary>What goes in the checkbox value and in the address bar (?voc=knight).</summary>
        public string Value { get; set; } = string.Empty;
        public string Label { get; set; } = string.Empty;
        /// <summary>How many items in stock match this box.</summary>
        public int Count { get; set; }
        /// <summary>Level ranges only: lowest and highest level in the range (inclusive).</summary>
        public int Min { get; set; }
        public int Max { get; set; }
    }

    /// <summary>The store page (Home/Index): every Available item.</summary>
    public class StoreViewModel
    {
        public List<StoreItemViewModel> Items { get; set; } = new();
        public bool DatabaseConfigured { get; set; }
        /// <summary>True for a signed-in buyer; false for a visitor (who is sent to Login by "Add to cart").</summary>
        public bool IsBuyer { get; set; }
        public Currency Currency { get; set; } = Currency.CAD;

        // ----- Filter panel: only values that some item in stock has, with how many items have it -----
        public List<StoreFilterOption> VocationOptions { get; set; } = new();
        public List<StoreFilterOption> PvpOptions { get; set; } = new();
        public List<StoreFilterOption> ServerOptions { get; set; } = new();
        public List<StoreFilterOption> LevelOptions { get; set; } = new();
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
