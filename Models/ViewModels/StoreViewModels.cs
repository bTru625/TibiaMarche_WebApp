namespace TibiaMarche_WebApp.Models.ViewModels
{
    // A store card or a cart row.
    public class StoreItemViewModel
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string ImageUrl { get; set; } = string.Empty;
        public string Server { get; set; } = string.Empty;   // "Nociva (Open PvP)"
        public string Price { get; set; } = string.Empty;    // "12.34 USD"
        public bool InCart { get; set; }

        // For the store filters only (data- attributes on the card).
        public string VocationKeys { get; set; } = "any";    // "knight druid", or "any"
        public string PvpType { get; set; } = string.Empty;  // "OPEN_PVP", empty if the server isn't on the list
        public string ServerName { get; set; } = string.Empty;
        public int Level { get; set; }                        // 0 = no level
        public double PriceValue { get; set; }
    }

    // One checkbox in the filter panel, shown as "Knight (12)".
    public class StoreFilterOption
    {
        public string Value { get; set; } = string.Empty;    // also used in the URL, e.g. ?voc=knight
        public string Label { get; set; } = string.Empty;
        public int Count { get; set; }
        public int Min { get; set; }                          // level ranges only
        public int Max { get; set; }
    }

    public class StoreViewModel
    {
        public List<StoreItemViewModel> Items { get; set; } = new();
        public bool DatabaseConfigured { get; set; }
        public bool IsBuyer { get; set; }
        public Currency Currency { get; set; } = Currency.CAD;

        public List<StoreFilterOption> VocationOptions { get; set; } = new();
        public List<StoreFilterOption> PvpOptions { get; set; } = new();
        public List<StoreFilterOption> ServerOptions { get; set; } = new();
        public List<StoreFilterOption> LevelOptions { get; set; } = new();
    }

    public class CartViewModel
    {
        public List<StoreItemViewModel> Items { get; set; } = new();
        public string Total { get; set; } = string.Empty;
        public bool DatabaseConfigured { get; set; }
        public bool Failed { get; set; }
    }
}
