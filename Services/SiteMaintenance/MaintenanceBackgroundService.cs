namespace TibiaMarche_WebApp.Services.SiteMaintenance
{
    /// <summary>
    /// W22: every few seconds, asks MaintenanceService to start the daily window on time, apply what a running
    /// maintenance needs and end it. Same style as OrderExpiryService: errors are logged and never escape.
    /// </summary>
    public class MaintenanceBackgroundService : BackgroundService
    {
        private static readonly TimeSpan Interval = TimeSpan.FromSeconds(10);

        private readonly MaintenanceService _maintenance;
        private readonly ILogger<MaintenanceBackgroundService> _logger;

        public MaintenanceBackgroundService(MaintenanceService maintenance, ILogger<MaintenanceBackgroundService> logger)
        {
            _maintenance = maintenance;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            using var timer = new PeriodicTimer(Interval);
            do
            {
                try
                {
                    await _maintenance.TickAsync(stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    return;   // the app is shutting down
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "The maintenance check failed. Trying again in a few seconds.");
                }
            }
            while (await WaitAsync(timer, stoppingToken));
        }

        private static async Task<bool> WaitAsync(PeriodicTimer timer, CancellationToken stoppingToken)
        {
            try
            {
                return await timer.WaitForNextTickAsync(stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return false;
            }
        }
    }
}
