using System.Net;
using System.Text.Json;

namespace TibiaMarche_WebApp.Services.TibiaData
{
    /// <summary>What TibiaData said about a character.</summary>
    public enum CharacterLookup
    {
        Found,        // it exists; World says where
        NotFound,     // no character with that name
        Unreachable   // TibiaData did not answer (down, slow, changed): checkout allows it and logs a warning
    }

    public record CharacterCheck(CharacterLookup Result, string? Name = null, string? World = null);

    /// <summary>
    /// Checks a Tibia character with the free TibiaData API: GET https://api.tibiadata.com/v4/character/{name}.
    /// Used at checkout so items are delivered to a character that exists on the right server.
    ///
    /// The answer looks like { "character": { "character": { "name": "Bubble", "world": "Antica", ... } } }.
    /// A missing character comes back as HTTP 404, or (older versions) as 200 with an empty name: both mean NotFound.
    /// Anything else (timeout, 5xx, odd JSON) is Unreachable, so a TibiaData outage never blocks a sale.
    /// </summary>
    public class TibiaDataClient
    {
        public const string HttpClientName = "TibiaData";

        private readonly IHttpClientFactory _httpClientFactory;
        private readonly ILogger<TibiaDataClient> _logger;

        public TibiaDataClient(IHttpClientFactory httpClientFactory, ILogger<TibiaDataClient> logger)
        {
            _httpClientFactory = httpClientFactory;
            _logger = logger;
        }

        public async Task<CharacterCheck> CheckCharacterAsync(string name, CancellationToken ct = default)
        {
            try
            {
                HttpClient http = _httpClientFactory.CreateClient(HttpClientName);
                using HttpResponseMessage response = await http.GetAsync("v4/character/" + Uri.EscapeDataString(name), ct);

                if (response.StatusCode == HttpStatusCode.NotFound)
                {
                    return new CharacterCheck(CharacterLookup.NotFound);
                }
                if (!response.IsSuccessStatusCode)
                {
                    _logger.LogWarning("TibiaData answered {Status} for character {Name}.", (int)response.StatusCode, name);
                    return new CharacterCheck(CharacterLookup.Unreachable);
                }

                using JsonDocument doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
                if (doc.RootElement.TryGetProperty("character", out JsonElement outer)
                    && outer.TryGetProperty("character", out JsonElement character))
                {
                    string foundName = character.TryGetProperty("name", out JsonElement n) ? n.GetString() ?? "" : "";
                    string world = character.TryGetProperty("world", out JsonElement w) ? w.GetString() ?? "" : "";
                    return foundName.Length == 0
                        ? new CharacterCheck(CharacterLookup.NotFound)
                        : new CharacterCheck(CharacterLookup.Found, foundName, world);
                }

                // 200 but not the shape we know: treat it like an outage rather than wrongly saying "not found".
                _logger.LogWarning("TibiaData answered an unexpected format for character {Name}.", name);
                return new CharacterCheck(CharacterLookup.Unreachable);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or InvalidOperationException)
            {
                if (ct.IsCancellationRequested)
                {
                    throw;
                }
                _logger.LogWarning(ex, "TibiaData could not be reached to check character {Name}.", name);
                return new CharacterCheck(CharacterLookup.Unreachable);
            }
        }
    }
}
