using System.ComponentModel.DataAnnotations;
using TibiaMarche_WebApp.Services.Data;

namespace TibiaMarche_WebApp.Models.ViewModels
{
    public class ItemRowViewModel
    {
        public ItemRecord Item { get; set; } = null!;
        public double? BreakEven { get; set; }

        /// <summary>In Cart, Sold or Delivered: cannot be edited, held or deleted.</summary>
        public bool Locked { get; set; }
        public string LockReason { get; set; } = string.Empty;
    }

    public class ItemListViewModel
    {
        public List<ItemRowViewModel> Rows { get; set; } = new();
        public int Page { get; set; } = 1;
        public int TotalPages { get; set; } = 1;
        public int TotalItems { get; set; }
        public bool DatabaseConfigured { get; set; }
        public bool GoldRateMissing { get; set; }
    }

    /// <summary>What the Edit Item form posts. Only Level and Price are editable (decided 2026-12-02; gold paid is read-only).</summary>
    public class ItemEditInput
    {
        public int Id { get; set; }

        [Required, Range(1, 5000, ErrorMessage = "Level must be between 1 and 5000.")]
        public int? Level { get; set; }

        [Required, Range(0.01, 1_000_000, ErrorMessage = "Price must be greater than 0.")]
        public double? Price { get; set; }
    }

    public class ItemEditViewModel
    {
        public ItemRecord Item { get; set; } = null!;
        public ItemEditInput Input { get; set; } = new();
        public double? GoldRate { get; set; }
        public bool Locked { get; set; }
        public string LockReason { get; set; } = string.Empty;
    }

    // Numbers come in as strings so AdminController.ItemAdd can show the same errors as Android.
    public class ItemAddInput
    {
        public string? ItemName { get; set; }
        public string? Server { get; set; }
        public string? Level { get; set; }

        // Left empty on purpose so "Choose at least one vocation." shows when nothing is ticked.
        public List<Vocation> Vocations { get; set; } = new();

        public string? Img { get; set; }
        public string? Description { get; set; }
        public string? GoldPaid { get; set; }

        // Price helper only, not saved.
        public string? Profit { get; set; }

        public string? Price { get; set; }
    }

    public class ItemAddViewModel
    {
        public ItemAddInput Input { get; set; } = new();

        // CAD per 1M gold, null if not set
        public double? GoldRate { get; set; }

        public bool DatabaseConfigured { get; set; }

        public IReadOnlyList<Item> Catalog { get; set; } = new List<Item>();
    }

    public class GoldRateViewModel
    {
        /// <summary>CAD per 1,000,000 gold, or null when not set yet.</summary>
        public double? Rate { get; set; }
        public bool DatabaseConfigured { get; set; }

        /// <summary>W23: when the currency rates were last updated, when the next refresh is, and the last error.</summary>
        public TibiaMarche_WebApp.Services.ExchangeRates.ExchangeRateStatus? ExchangeRates { get; set; }
    }

    public class RequestGroupViewModel
    {
        public string ItemName { get; set; } = string.Empty;
        public string ServerName { get; set; } = string.Empty;
        public string ImageUrl { get; set; } = string.Empty;
        public int Count { get; set; }
        public DateTimeOffset Latest { get; set; }
    }

    public class RequestListViewModel
    {
        public List<RequestGroupViewModel> Groups { get; set; } = new();
        public bool DatabaseConfigured { get; set; }
    }
}
