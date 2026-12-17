using System.Text.Json;
using TibiaMarche_WebApp.Models;

namespace TibiaMarche_WebApp.Services
{
    public class WeaponService
    {
        private readonly List<Weapon> _weapons;

        public WeaponService(IWebHostEnvironment env)
        {
            string path = Path.Combine(env.WebRootPath, "data", "weapons.json");
            string json = File.ReadAllText(path);

            _weapons = JsonSerializer.Deserialize<List<Weapon>>(json)
                       ?? throw new InvalidOperationException("Could not read " + path);
        }

        /// <summary>All weapons, sorted by name.</summary>
        public IReadOnlyList<Weapon> GetAll() => _weapons;

        /// <summary>
        /// Weapons that match the filters. Pass null (or 0 for maxLevel) to skip a filter.
        /// </summary>
        public List<Weapon> Filter(string? vocation, int maxLevel, string? search)
        {
            IEnumerable<Weapon> result = _weapons;

            if (!string.IsNullOrWhiteSpace(vocation))
                result = result.Where(w => w.IsForVocation(vocation));

            if (maxLevel > 0)
                result = result.Where(w => w.Level <= maxLevel);

            if (!string.IsNullOrWhiteSpace(search))
                result = result.Where(w => w.Name.Contains(search.Trim(), StringComparison.OrdinalIgnoreCase));

            return result.ToList();
        }

        /// <summary>The weapon with this exact name, or null if it isn't in the catalog.</summary>
        public Weapon? FindByName(string name) =>
            _weapons.FirstOrDefault(w => w.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
    }
}
