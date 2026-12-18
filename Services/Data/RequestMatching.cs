using TibiaMarche_WebApp.Models;

namespace TibiaMarche_WebApp.Services.Data
{
    /// <summary>
    /// W31: which items satisfy a request. An item matches a RequestedItem when the name and server are the same
    /// (compared with <see cref="RequestRepository.Normalise"/>) and the level is the same. Requests made since buyers
    /// no longer choose a level are saved with level <see cref="AnyLevel"/> (0) and match every level; older
    /// requests that still have a level only match that level. A request counts as fulfilled while any matching
    /// item is NOT Sold or Delivered. Buyers are only offered the Available ones. Android uses the same rule.
    /// </summary>
    public static class RequestMatching
    {
        /// <summary>Level saved on new requests: "any level" (buyers don't choose a level any more).</summary>
        public const int AnyLevel = 0;

        public static bool Matches(ItemRecord item, RequestedItemRecord wanted)
        {
            return (wanted.Level == AnyLevel || item.Level == wanted.Level)
                && RequestRepository.Normalise(item.Name) == RequestRepository.Normalise(wanted.ItemName)
                && RequestRepository.Normalise(item.Server) == RequestRepository.Normalise(wanted.ServerName);
        }

        /// <summary>In the store: anything except Sold and Delivered.</summary>
        public static bool IsInStore(ItemRecord item)
        {
            return item.Status != Status.Sold && item.Status != Status.Delivered;
        }

        /// <summary>Buyable right now.</summary>
        public static bool IsBuyable(ItemRecord item)
        {
            return item.Status == Status.Available;
        }
    }
}
