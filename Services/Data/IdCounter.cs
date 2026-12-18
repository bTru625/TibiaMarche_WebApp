using System.Text.Json;
using TibiaMarche_WebApp.Services.Firebase;

namespace TibiaMarche_WebApp.Services.Data
{
    /// <summary>
    /// Hands out whole-number ids (1, 2, 3...) for new items and orders, the same way the Android app does
    /// for items (ItemRepository.add): items use meta/nextItemId, orders use meta/nextOrderId.
    ///
    /// Steps:
    ///  1. Read every key under the list (items/ or orders/) and find the highest whole-number id, in case
    ///     something was added without the counter.
    ///  2. Set the counter to max(counter, highest) + 1 with a conditional write (ETag). If someone else took a
    ///     number at the same moment, the write is refused: read the counter again and retry.
    /// </summary>
    public static class IdCounter
    {
        private const int MaxAttempts = 5;

        /// <summary>The new id, or null when the counter kept changing (or would not fit in an int).</summary>
        public static async Task<int?> TakeNextAsync(RealtimeDatabaseClient db, string listPath, string counterPath, CancellationToken ct = default)
        {
            long highest = await GetHighestIdAsync(db, listPath, ct);

            for (int attempt = 0; attempt < MaxAttempts; attempt++)
            {
                (long? current, string? etag) = await db.GetWithETagAsync<long?>(counterPath, ct);
                if (etag == null)
                {
                    return null;
                }

                long next = Math.Max(current ?? 0, highest) + 1;
                if (next > int.MaxValue)
                {
                    return null;   // the website keeps ids as 32-bit numbers
                }
                if (await db.PutIfMatchAsync(counterPath, next, etag, ct))
                {
                    return (int)next;
                }
                // Someone else took a number at the same moment: read the counter again.
            }
            return null;
        }

        /// <summary>The highest whole-number key under <paramref name="listPath"/> (0 when there are none).</summary>
        private static async Task<long> GetHighestIdAsync(RealtimeDatabaseClient db, string listPath, CancellationToken ct)
        {
            JsonElement root = await db.GetAsync<JsonElement>(listPath, ct);
            long highest = 0;

            if (root.ValueKind == JsonValueKind.Object)
            {
                foreach (JsonProperty property in root.EnumerateObject())
                {
                    if (long.TryParse(property.Name, out long key))
                    {
                        highest = Math.Max(highest, key);
                    }
                }
            }
            else if (root.ValueKind == JsonValueKind.Array)
            {
                // Firebase sends an array when the keys are 0,1,2...: the last index is the highest key.
                highest = Math.Max(0, root.GetArrayLength() - 1);
            }
            return highest;
        }
    }
}
