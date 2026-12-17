namespace TibiaMarche_WebApp.Services.Data
{
    /// <summary>
    /// The items buyers may request (decided 2026-12-02): a hardcoded list, updated by hand in the code
    /// when needed. Android has the same list in ItemNameList.java: keep the two in step.
    ///
    /// TODO(B): the names below are PLACEHOLDERS until the real list is provided. Replace them here and
    /// in Android's ItemNameList.java. Everything that uses this list picks up the change automatically:
    /// the save-time check and the item suggestions in RequestController (see the TODOs there).
    /// </summary>
    public static class ItemNameList
    {
        public static IReadOnlyList<string> All { get; } = new List<string>
        {
            "Magic Plate Armor",
            "Golden Legs",
            "Demon Helmet",
        };

        /// <summary>The list's own spelling of <paramref name="name"/>, or null when it is not on the list.
        /// Compared ignoring case and extra spaces (same rule as RequestRepository.Normalise).</summary>
        public static string? Find(string? name)
        {
            string wanted = RequestRepository.Normalise(name);
            return All.FirstOrDefault(n => RequestRepository.Normalise(n) == wanted);
        }
    }
}
