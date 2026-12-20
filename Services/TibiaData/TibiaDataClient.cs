using System.Net;
using System.Text.Json;

namespace TibiaMarche_WebApp.Services.TibiaData
{
    public enum CharacterLookup
    {
        Found,
        NotFound,
        Unreachable   // TibiaData down or answered something odd, checkout lets it through
    }

    public record CharacterCheck(CharacterLookup Result, string? Name = null, string? World = null);

    // Looks up a character on TibiaData (api.tibiadata.com/v4/character/{name}) so checkout can check the name and world.
    // Not found = 404, or a 200 with an empty name. Anything else that goes wrong counts as Unreachable,
    // we don't want a TibiaData outage to block sales.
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

                // Unknown format, safer to treat it as down than to say "not found".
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
