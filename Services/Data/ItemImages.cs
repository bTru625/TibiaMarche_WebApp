namespace TibiaMarche_WebApp.Services.Data
{
    /// <summary>
    /// Turns the "img" value of an item into an address for an &lt;img src="..."&gt;.
    /// Use it everywhere an item picture is shown (store, cart, admin pages, request pages).
    ///
    ///   "items/abyss_hammer.gif"        -> "/images/items/abyss_hammer.gif"  (catalog picture in wwwroot/images/)
    ///   "https://example.com/a.gif"     -> used as it is (older items in Firebase may still have a full link)
    ///   "" or null                      -> the placeholder picture
    /// </summary>
    public static class ItemImages
    {
        /// <summary>Shown when an item has no picture (wwwroot/images/item-placeholder.svg).</summary>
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
