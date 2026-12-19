using System.Text.Json;
using TibiaMarche_WebApp.Services.Firebase;

namespace TibiaMarche_WebApp.Services.SiteMaintenance
{
    /// <summary>
    /// W22: reads "is the site in maintenance right now?" for the middleware, the banner, checkout and the admin page.
    /// The stored window (maintenance/current) is cached for a few seconds, so a page view does not read the database;
    /// the phase (Warning / Active) is worked out from the clock on every call.
    ///
    /// Only reads. <see cref="MaintenanceService"/> changes things (it depends on OrderService, so this class
    /// is kept separate so OrderService and the others can use it without a circular dependency).
    /// </summary>
    public class MaintenanceState
    {
        public const string CurrentPath = "maintenance/current";
        private static readonly TimeSpan CacheTime = TimeSpan.FromSeconds(5);

        private readonly RealtimeDatabaseClient _db;
        private readonly ILogger<MaintenanceState> _logger;

        private MaintenanceWindow? _window;
        private long _readAtMs;          // 0 = never read
        private readonly object _lock = new();

        public MaintenanceState(RealtimeDatabaseClient db, ILogger<MaintenanceState> logger)
        {
            _db = db;
            _logger = logger;
        }

        public static long NowMs() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

        /// <summary>The status right now. Never throws: when the database can't be read, the last known window is used.</summary>
        public async Task<MaintenanceStatus> GetAsync(CancellationToken ct = default)
        {
            long now = NowMs();
            bool stale;
            lock (_lock)
            {
                stale = _readAtMs == 0 || now - _readAtMs > (long)CacheTime.TotalMilliseconds;
            }

            if (stale && _db.IsConfigured)
            {
                try
                {
                    MaintenanceWindow? fresh = await _db.GetAsync<MaintenanceWindow>(CurrentPath, ct);
                    lock (_lock)
                    {
                        _window = fresh;
                        _readAtMs = now;
                    }
                }
                catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException or JsonException)
                {
                    _logger.LogWarning(ex, "Could not read the maintenance window; using the last known one.");
                    lock (_lock)
                    {
                        _readAtMs = now;   // do not retry on every request
                    }
                }
            }

            MaintenanceWindow? window;
            lock (_lock)
            {
                window = _window;
            }
            return MaintenanceStatus.Compute(window, now);
        }

        /// <summary>Set by MaintenanceService right after it changes maintenance/current, so everyone sees the change at once.</summary>
        public void Remember(MaintenanceWindow? window)
        {
            lock (_lock)
            {
                _window = window;
                _readAtMs = NowMs();
            }
        }
    }
}
