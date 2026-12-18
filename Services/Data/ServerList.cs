using TibiaMarche_WebApp.Models;

namespace TibiaMarche_WebApp.Services.Data
{
    /// <summary>
    /// Every Tibia server (world) and its PvP type, for dropdowns and checks.
    /// Source: the official world list on tibia.com (https://www.tibia.com/community/?subtopic=worlds),
    /// read through the TibiaData API on 2026-12-17: 90 worlds.
    ///
    /// The Android app has the SAME list in Services/ServerList.java: keep the two in step, so an item
    /// or request saved in one app matches the other. When CipSoft opens, closes or merges a world,
    /// update both files.
    /// </summary>
    public static class ServerList
    {
        public static IReadOnlyList<Server> All { get; } = new List<Server>
        {
            new("Antica",     ServerType.OPEN_PVP),
            new("Astera",     ServerType.OPTIONAL_PVP),
            new("Belobra",    ServerType.OPTIONAL_PVP),
            new("Bona",       ServerType.OPTIONAL_PVP),
            new("Calmera",    ServerType.OPTIONAL_PVP),
            new("Celebra",    ServerType.OPTIONAL_PVP),
            new("Celesta",    ServerType.OPTIONAL_PVP),
            new("Collabra",   ServerType.OPTIONAL_PVP),
            new("Descubra",   ServerType.OPTIONAL_PVP),
            new("Deslumbra",  ServerType.OPTIONAL_PVP),
            new("Dia",        ServerType.OPTIONAL_PVP),
            new("Dracobra",   ServerType.OPEN_PVP),
            new("Eclipta",    ServerType.RETRO_OPEN_PVP),
            new("Epoca",      ServerType.RETRO_OPEN_PVP),
            new("Escura",     ServerType.RETRO_OPEN_PVP),
            new("Farsabra",   ServerType.OPEN_PVP),
            new("Faunera",    ServerType.OPTIONAL_PVP),
            new("Ferobra",    ServerType.OPEN_PVP),
            new("Firmera",    ServerType.RETRO_OPEN_PVP),
            new("Floribra",   ServerType.OPTIONAL_PVP),
            new("Gentebra",   ServerType.OPTIONAL_PVP),
            new("Gladera",    ServerType.OPTIONAL_PVP),
            new("Harmonia",   ServerType.OPTIONAL_PVP),
            new("Havera",     ServerType.OPEN_PVP),
            new("Honbra",     ServerType.OPEN_PVP),
            new("Hostera",    ServerType.OPEN_PVP),
            new("Idyllia",    ServerType.OPTIONAL_PVP),
            new("Ignibra",    ServerType.RETRO_OPEN_PVP),
            new("Inabra",     ServerType.OPEN_PVP),
            new("Issobra",    ServerType.OPTIONAL_PVP),
            new("Jadebra",    ServerType.OPEN_PVP),
            new("Jambra",     ServerType.OPEN_PVP),
            new("Jinxibra",   ServerType.RETRO_OPEN_PVP),
            new("Junera",     ServerType.OPTIONAL_PVP),
            new("Kalanta",    ServerType.OPTIONAL_PVP),
            new("Kalibra",    ServerType.OPTIONAL_PVP),
            new("Kanda",      ServerType.OPTIONAL_PVP),
            new("Karmeya",    ServerType.OPTIONAL_PVP),
            new("Lobera",     ServerType.OPEN_PVP),
            new("Luminera",   ServerType.OPTIONAL_PVP),
            new("Lutabra",    ServerType.RETRO_OPEN_PVP),
            new("Maligna",    ServerType.OPEN_PVP),
            new("Menera",     ServerType.OPTIONAL_PVP),
            new("Monstera",   ServerType.RETRO_HARDCORE_PVP),
            new("Monza",      ServerType.OPTIONAL_PVP),
            new("Mortabra",   ServerType.RETRO_OPEN_PVP),
            new("Mystera",    ServerType.RETRO_OPEN_PVP),
            new("Nebulera",   ServerType.OPEN_PVP),
            new("Nefera",     ServerType.OPTIONAL_PVP),
            new("Nevia",      ServerType.OPTIONAL_PVP),
            new("Nociva",     ServerType.OPEN_PVP),
            new("Oceanis",    ServerType.OPTIONAL_PVP),
            new("Ombra",      ServerType.OPEN_PVP),
            new("Opulera",    ServerType.OPEN_PVP),
            new("Ourobra",    ServerType.OPEN_PVP),
            new("Pacera",     ServerType.OPTIONAL_PVP),
            new("Peloria",    ServerType.OPEN_PVP),
            new("Penumbra",   ServerType.RETRO_OPEN_PVP),
            new("Premia",     ServerType.OPEN_PVP),
            new("Quelibra",   ServerType.OPEN_PVP),
            new("Quidera",    ServerType.OPEN_PVP),
            new("Quintera",   ServerType.OPEN_PVP),
            new("Quirina",    ServerType.OPTIONAL_PVP),
            new("Rasteibra",  ServerType.OPEN_PVP),
            new("Refugia",    ServerType.OPTIONAL_PVP),
            new("Retalia",    ServerType.RETRO_HARDCORE_PVP),
            new("Secura",     ServerType.OPTIONAL_PVP),
            new("Serdebra",   ServerType.OPEN_PVP),
            new("Sinistra",   ServerType.RETRO_OPEN_PVP),
            new("Solidera",   ServerType.OPEN_PVP),
            new("Stralis",    ServerType.OPTIONAL_PVP),
            new("Talera",     ServerType.OPEN_PVP),
            new("Tempestera", ServerType.RETRO_OPEN_PVP),
            new("Terribra",   ServerType.RETRO_HARDCORE_PVP),
            new("Thyria",     ServerType.OPEN_PVP),
            new("Tornabra",   ServerType.OPEN_PVP),
            new("Ulmyra",     ServerType.OPTIONAL_PVP),
            new("Unebra",     ServerType.OPEN_PVP),
            new("Ustebra",    ServerType.OPTIONAL_PVP),
            new("Venebra",    ServerType.OPTIONAL_PVP),
            new("Victoris",   ServerType.OPEN_PVP),
            new("Vunira",     ServerType.OPEN_PVP),
            new("Westera",    ServerType.OPEN_PVP),
            new("Wickera",    ServerType.RETRO_OPEN_PVP),
            new("Wintera",    ServerType.OPEN_PVP),
            new("Xyla",       ServerType.OPEN_PVP),
            new("Yonabra",    ServerType.OPTIONAL_PVP),
            new("Yovera",     ServerType.OPTIONAL_PVP),
            new("Zuna",       ServerType.HARDCORE_PVP),
            new("Zunera",     ServerType.HARDCORE_PVP),
        };

        public static bool Exists(string? name)
        {
            return All.Any(s => string.Equals(s.Name, name, StringComparison.Ordinal));
        }

        /// <summary>The server with this name (case ignored), or null when it is not on the list.</summary>
        public static Server? Find(string? name)
        {
            return All.FirstOrDefault(s => string.Equals(s.Name, name?.Trim(), StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>
        /// How a server is shown to buyers: "Nociva (Open PvP)".
        /// A name that is not on the list (an old item, a merged world) is shown as it is.
        /// </summary>
        public static string DisplayName(string? name)
        {
            Server? server = Find(name);
            return server == null ? (name ?? string.Empty) : server.NameAndType;
        }
    }
}
