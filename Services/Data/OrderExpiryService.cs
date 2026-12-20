using TibiaMarche_WebApp.Services.Firebase;

namespace TibiaMarche_WebApp.Services.Data
{
    // Runs every minute and cancels orders that weren't paid in time, so the items go back to the store.
    // Same pattern as ExchangeRateRefreshService.
    public class OrderExpiryService : BackgroundService
    {
        private static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);

        private readonly OrderService _orders;
        private readonly RealtimeDatabaseClient _database;
        private readonly ILogger<OrderExpiryService> _logger;

        public OrderExpiryService(OrderService orders, RealtimeDatabaseClient database, ILogger<OrderExpiryService> logger)
        {
            _orders = orders;
            _database = database;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            if (!_database.IsConfigured)
            {
                _logger.LogWarning("Order expiry is OFF: Realtime Database is not configured (Firebase:ServiceAccountKeyPath).");
                return;
            }

            using var timer = new PeriodicTimer(Interval);
            do
            {
                try
                {
                    int cancelled = await _orders.ExpireOldOrdersAsync(stoppingToken);
                    if (cancelled > 0)
                    {
                        _logger.LogInformation("Cancelled {Count} unpaid order(s): payment time ran out.", cancelled);
                    }
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    return;
                }
                catch (Exception ex)
                {
                    // Log and keep going, we don't want this to take the site down.
                    _logger.LogError(ex, "Checking for expired orders failed. Trying again in a minute.");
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
