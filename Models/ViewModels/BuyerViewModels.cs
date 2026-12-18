using System.ComponentModel.DataAnnotations;

namespace TibiaMarche_WebApp.Models.ViewModels
{
    /// <summary>What the buyer's Request Item form posts.</summary>
    public class RequestFormInput : IValidatableObject
    {
        [Required(ErrorMessage = "Enter the item you are looking for."), StringLength(80)]
        [Display(Name = "Item")]
        public string? ItemName { get; set; }

        [Required(ErrorMessage = "Choose a server.")]
        [Display(Name = "Server")]
        public string? ServerName { get; set; }

        [Required(ErrorMessage = "Enter the level of the item.")]
        [Range(1, 5000, ErrorMessage = "Level must be between 1 and 5000.")]
        [Display(Name = "Level")]
        public int? Level { get; set; }

        /// <summary>false = notify the account email, true = notify AltEmail.</summary>
        public bool UseAltEmail { get; set; }

        [Display(Name = "Alternative email")]
        public string? AltEmail { get; set; }

        public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
        {
            if (UseAltEmail && (string.IsNullOrWhiteSpace(AltEmail) || !new EmailAddressAttribute().IsValid(AltEmail)))
            {
                yield return new ValidationResult("Enter a valid email address.", new[] { nameof(AltEmail) });
            }
        }
    }

    public class KnownItemViewModel
    {
        public string Name { get; set; } = string.Empty;
        public string Img { get; set; } = string.Empty;
    }

    /// <summary>One item in the store, as offered to a buyer (price in CAD) with a link to its page.</summary>
    public class ListingViewModel
    {
        public int ItemId { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Server { get; set; } = string.Empty;
        public int Level { get; set; }
        public double PriceCad { get; set; }
        public string Img { get; set; } = string.Empty;
    }

    public class MyRequestViewModel
    {
        public string Id { get; set; } = string.Empty;
        public string ItemName { get; set; } = string.Empty;
        public string ServerName { get; set; } = string.Empty;
        public int Level { get; set; }
        public DateTimeOffset CreatedAt { get; set; }
        /// <summary>True while any matching item is not Sold or Delivered.</summary>
        public bool IsFulfilled { get; set; }
        /// <summary>The matching items that can be bought right now (Available only).</summary>
        public List<ListingViewModel> Available { get; set; } = new();
    }

    public class MyRequestsViewModel
    {
        public List<MyRequestViewModel> Requests { get; set; } = new();
        public bool DatabaseConfigured { get; set; }
    }

    public class RequestFormViewModel
    {
        public RequestFormInput Input { get; set; } = new();
        public List<string> Servers { get; set; } = new();
        public List<KnownItemViewModel> KnownItems { get; set; } = new();
        public string? AccountEmail { get; set; }
        public bool Submitted { get; set; }

        /// <summary>Set when the item is already in the store: no request is made, these are shown instead.</summary>
        public bool AlreadyInStore { get; set; }
        /// <summary>The matching items that can be bought now (can be empty when the matches are held or in a cart).</summary>
        public List<ListingViewModel> InStore { get; set; } = new();
    }

    public class AccountViewModel
    {
        public string Email { get; set; } = string.Empty;
        public bool IsAdmin { get; set; }
        public Currency Currency { get; set; } = Currency.CAD;
        /// <summary>Currencies the dropdown offers: CAD plus those with a loaded rate.</summary>
        public List<Currency> AvailableCurrencies { get; set; } = new() { Currency.CAD };
        public string ExamplePrice { get; set; } = string.Empty;
    }
}
