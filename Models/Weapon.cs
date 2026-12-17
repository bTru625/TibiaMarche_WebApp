using System.Text.Json.Serialization;

namespace TibiaMarche_WebApp.Models
{
    public class Weapon
    {
        [JsonPropertyName("name")]
        public string Name { get; set; } = "";

        [JsonPropertyName("description")]
        public string Description { get; set; } = "";

        /// "knight", "paladin", "sorcerer", "druid", "monk"
        [JsonPropertyName("vocations")]
        public List<string> Vocations { get; set; } = new();

        [JsonPropertyName("level")]
        public int Level { get; set; }

        [JsonPropertyName("image")]
        public string Image { get; set; } = "";

        [JsonIgnore]
        public string ImageUrl => "/images/" + Image;

        /// True if a character of this vocation can wield the weapon.
        public bool IsForVocation(string vocation) =>
            Vocations.Contains(vocation.ToLowerInvariant());
    }
}
