using System.Text.Json;
using TibiaMarche_WebApp.Models;

namespace TibiaMarche_WebApp.Services.Data
{
    /// <summary>
    /// The catalog of every item the store knows about, read from wwwroot/data/items.json.
    ///
    /// Not to be confused with ItemRepository: that one holds the items actually for sale in Firebase
    /// (with price, server, status...). The catalog only has the fixed game data of each item:
    /// name, description, picture, level and vocations. For now it only lists weapons; other equipment
    /// will be added to the same file later.
    ///
    /// Registered as a singleton in Program.cs, so the file is read once when the website starts and
    /// the list stays in memory.
    /// </summary>
    public class ItemCatalog
    {
        private readonly List<Item> _items;

        public ItemCatalog(IWebHostEnvironment env)
        {
            string path = Path.Combine(env.WebRootPath, "data", "items.json");
            string json = File.ReadAllText(path);

            _items = new List<Item>();

            // items.json is an array of objects like:
            //   { "name": "Abyss Hammer", "description": "...", "vocations": ["knight"], "level": 60, "img": "items/abyss_hammer.gif" }
            using JsonDocument document = JsonDocument.Parse(json);
            foreach (JsonElement entry in document.RootElement.EnumerateArray())
            {
                var vocationNames = new List<string>();
                foreach (JsonElement vocation in entry.GetProperty("vocations").EnumerateArray())
                {
                    vocationNames.Add(vocation.GetString() ?? string.Empty);
                }

                _items.Add(new Item(
                    entry.GetProperty("name").GetString() ?? string.Empty,
                    entry.GetProperty("description").GetString() ?? string.Empty,
                    entry.GetProperty("img").GetString() ?? string.Empty,
                    entry.GetProperty("level").GetInt32(),
                    Item.VocationsFromNames(vocationNames)));
            }

            _items = _items.OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase).ToList();
        }

        /// <summary>All catalog items, sorted by name.</summary>
        public IReadOnlyList<Item> GetAll() => _items;

        /// <summary>
        /// Catalog items that match the filters. Pass null to skip the vocation or search filter,
        /// and 0 to skip the level filter.
        /// </summary>
        /// <param name="vocation">Only items this vocation can use (items for ANY always match).</param>
        /// <param name="maxLevel">Only items that need this level or lower.</param>
        /// <param name="search">Only items whose name contains this text (case ignored).</param>
        public List<Item> Filter(Vocation? vocation, int maxLevel, string? search)
        {
            IEnumerable<Item> result = _items;

            if (vocation.HasValue)
            {
                result = result.Where(i => i.CanBeUsedBy(vocation.Value));
            }
            if (maxLevel > 0)
            {
                result = result.Where(i => i.Level <= maxLevel);
            }
            if (!string.IsNullOrWhiteSpace(search))
            {
                result = result.Where(i => i.Name.Contains(search.Trim(), StringComparison.OrdinalIgnoreCase));
            }
            return result.ToList();
        }

        /// <summary>
        /// The catalog item with this name, or null when it is not in the catalog.
        /// Names are compared ignoring case and extra spaces (same rule as RequestRepository.Normalise),
        /// so "  abyss  hammer" finds "Abyss Hammer".
        /// </summary>
        public Item? FindByName(string? name)
        {
            string wanted = RequestRepository.Normalise(name);
            return _items.FirstOrDefault(i => RequestRepository.Normalise(i.Name) == wanted);
        }
    }
}
