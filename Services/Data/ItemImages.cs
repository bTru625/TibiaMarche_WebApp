namespace TibiaMarche_WebApp.Services.Data
{
    // Builds the <img src> for an item's "img" field.
    // "items/axe.gif" -> "/images/items/axe.gif", full links are kept (some old items have them), empty -> placeholder.
    public static class ItemImages
    {
        public const string Placeholder = "/images/item-placeholder.svg";

        public static string Url(string? img)
        {
            if (string.IsNullOrWhiteSpace(img))
            {
                return Placeholder;
            }
            if (img.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                img.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                return img;
            }
            return "/images/" + img.TrimStart('/');
        }
    }
}
