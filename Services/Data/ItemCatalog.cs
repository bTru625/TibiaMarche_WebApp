using System.Text.Json;
using TibiaMarche_WebApp.Models;

namespace TibiaMarche_WebApp.Services.Data
{
    // Game data for every item we know (wwwroot/data/items.json): name, description, picture, level, vocations.
    // Not the same as ItemRepository, which is what's actually for sale in Firebase.
    // Singleton, so the file is only read once at startup. Only weapons for now.
    public class ItemCatalog
    {
        private readonly List<Item> _items;

        public ItemCatalog(IWebHostEnvironment env)
        {
            string path = Path.Combine(env.WebRootPath, "data", "items.json");
            string json = File.ReadAllText(path);

            _items = new List<Item>();

            // Each entry: { "name", "description", "vocations": ["knight"], "level", "img": "items/abyss_hammer.gif" }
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

        public IReadOnlyList<Item> GetAll() => _items;

        // null vocation / search or maxLevel 0 means "don't filter on that".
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

        // Ignores case and extra spaces, same as requests do ("  abyss  hammer" finds "Abyss Hammer").
        public Item? FindByName(string? name)
        {
            string wanted = RequestRepository.Normalise(name);
            return _items.FirstOrDefault(i => RequestRepository.Normalise(i.Name) == wanted);
        }
    }
}
