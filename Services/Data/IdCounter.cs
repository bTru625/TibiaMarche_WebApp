using System.Text.Json;
using TibiaMarche_WebApp.Services.Firebase;

namespace TibiaMarche_WebApp.Services.Data
{
    // Next number id for items (meta/nextItemId) and orders (meta/nextOrderId), same idea as Android's ItemRepository.add.
    // We also look at the highest key already in the list in case something was added without bumping the counter.
    public static class IdCounter
    {
        private const int MaxAttempts = 5;

        // Returns null if the counter kept changing under us or the id doesn't fit in an int.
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
                    return null;
                }
                // The ETag makes this fail if someone else took a number in between; then we just retry.
                if (await db.PutIfMatchAsync(counterPath, next, etag, ct))
                {
                    return (int)next;
                }
            }
            return null;
        }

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
                // Firebase sends an array when the keys are 0,1,2...
                highest = Math.Max(0, root.GetArrayLength() - 1);
            }
            return highest;
        }
    }
}
