using TibiaMarche_WebApp.Models;

namespace TibiaMarche_WebApp.Services.Data
{
    /// <summary>
    /// W31: which items satisfy a request. An item matches a RequestedItem when the name, server and level are the
    /// same (names compared with <see cref="RequestRepository.Normalise"/>). A request counts as fulfilled while
    /// any matching item is NOT Sold or Delivered. Buyers are only offered the Available ones.
    /// </summary>
    public static class RequestMatching
    {
        public static bool Matches(ItemRecord item, RequestedItemRecord wanted)
        {
            return item.Level == wanted.Level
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
