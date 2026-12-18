using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace TibiaMarche_WebApp.Models
{
    public class Item
    {

        private int _id;
        private string _name = string.Empty;
        private string _img = string.Empty;
        private double _price;
        private Server _server = null!;
        private string _description = string.Empty;
        private int _level;
        private int _goldPaid;
        private string? _deliverTo = null;
        private List<Vocation> _vocations = new List<Vocation> { Vocation.ANY };
        private Status _status;

        // Parameterless constructor (model binding / Firestore)
        public Item()
        {
        }

        public Item(string name,
                    string img,
                    double price,
                    Server server,
                    string description,
                    int level,
                    int goldPaid,
                    Vocation vocation,
                    Status status)
        {
            _name = name;
            _img = img;
            _price = price;
            _server = server;
            _description = description;
            _level = level;
            _goldPaid = goldPaid;
            _deliverTo = null;   // no deliverTo on creation, unless you plan to add items that are already sold to use the app as a delivery reminder
            _vocations = new List<Vocation> { vocation };
            _status = status;
        }

        // Constructor for a catalog entry (one line of wwwroot/data/items.json, read by ItemCatalog).
        // Only the catalog fields are filled in. The store fields (id, price, server, goldPaid, status,
        // deliverTo) stay empty / default until the admin puts the item up for sale: see SetStoreDetails.
        public Item(string name,
                    string description,
                    string img,
                    int level,
                    List<Vocation> vocations)
        {
            _name = name;
            _description = description;
            _img = img;
            _level = level;
            Vocations = vocations;   // the property turns null into [ANY]
        }

        /// <summary>
        /// Fills in the store fields when the admin saves a catalog item for sale.
        /// The id is not set here: it is the key the item gets in Firebase (items/{id}).
        /// </summary>
        public void SetStoreDetails(double price, Server server, int goldPaid, Status status)
        {
            _price = price;
            _server = server;
            _goldPaid = goldPaid;
            _status = status;
            _deliverTo = null;   // nobody has bought it yet
        }

        /// <summary>
        /// Turns the lowercase vocation words from items.json ("knight", "paladin", ...) into Vocation
        /// values. Unknown words are skipped. If every vocation is listed (or none), the result is [ANY].
        /// </summary>
        public static List<Vocation> VocationsFromNames(IEnumerable<string> names)
        {
            var result = new List<Vocation>();
            foreach (string name in names)
            {
                // ignoreCase: true, so "knight" matches Vocation.KNIGHT
                if (Enum.TryParse(name, true, out Vocation vocation) && vocation != Vocation.ANY && !result.Contains(vocation))
                {
                    result.Add(vocation);
                }
            }

            // Every real vocation in the enum (everything except ANY).
            int allVocations = Enum.GetValues<Vocation>().Length - 1;
            if (result.Count == 0 || result.Count == allVocations)
            {
                return new List<Vocation> { Vocation.ANY };
            }
            return result;
        }

        /// <summary>
        /// The address to put in an &lt;img src&gt; for an item picture.
        /// Catalog pictures are local paths like "items/abyss_hammer.gif" (served from wwwroot/images/).
        /// Older items in Firebase may still hold a full http(s) URL: that one is used as it is.
        /// Returns "" when there is no picture.
        /// </summary>
        public static string ImageUrlFor(string? img)
        {
            if (string.IsNullOrWhiteSpace(img))
            {
                return string.Empty;
            }
            if (img.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                img.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                return img;
            }
            return "/images/" + img.TrimStart('/');
        }

        /// <summary>This item's picture address (see <see cref="ImageUrlFor"/>).</summary>
        public string ImageUrl => ImageUrlFor(_img);

        public int Id
        {
            get { return _id; }
            set { _id = value; }
        }

        public string Name
        {
            get { return _name; }
            set { _name = value; }
        }

        public string Img
        {
            get { return _img; }
            set { _img = value; }
        }

        public double Price
        {
            get { return _price; }
            set { _price = value; }
        }

        public Server Server
        {
            get { return _server; }
            set { _server = value; }
        }

        public string Description
        {
            get { return _description; }
            set { _description = value; }
        }

        public int Level
        {
            get { return _level; }
            set { _level = value; }
        }

        public int GoldPaid
        {
            get { return _goldPaid; }
            set { _goldPaid = value; }
        }

        public string? DeliverTo
        {
            get { return _deliverTo; }
            set { _deliverTo = value; }
        }

        /// <summary>Every vocation that can use the item (ANY means all).</summary>
        public List<Vocation> Vocations
        {
            get { return _vocations; }
            set { _vocations = value ?? new List<Vocation> { Vocation.ANY }; }
        }

        /// <summary>First vocation, or ANY when there are several or none (kept for older code).</summary>
        public Vocation Vocation
        {
            get { return _vocations.Count == 1 ? _vocations[0] : Vocation.ANY; }
            set { _vocations = new List<Vocation> { value }; }
        }

        public Status Status
        {
            get { return _status; }
            set { _status = value; }
        }

        public bool CanBeUsedBy(Vocation vocation)
        {
            return _vocations.Count == 0 || _vocations.Contains(Vocation.ANY) || _vocations.Contains(vocation);
        }

        public bool IsAvailable()
        {
            return _status.IsAvailable();
        }

        public bool IsDelivered()
        {
            return _status == Status.Delivered;
        }

        // Methods that do actions to an item

        private void RequiredStatus(Status expected, string action)
        {
            if (_status != expected)
            {
                throw new InvalidOperationException(
                    $"Cannot {action}: item is {_status.DisplayName()} but must be {expected.DisplayName()}");
            }
        }

        public void AddToCart()
        {
            RequiredStatus(Status.Available, "add to cart");
            _status = Status.In_Cart;
        }

        public void RemoveFromCart()
        {
            RequiredStatus(Status.In_Cart, "remove from cart");
            _status = Status.Available;
            _deliverTo = null;
        }

        public void MarkSold()
        {
            RequiredStatus(Status.In_Cart, "mark sold");
            if (string.IsNullOrWhiteSpace(_deliverTo))
            {
                throw new InvalidOperationException("Cannot mark sold: deliverTo is required.");
            }
            _status = Status.Sold;
        }

        public void MarkDelivered()
        {
            RequiredStatus(Status.Sold, "mark delivered");
            _status = Status.Delivered;
        }

    }
}