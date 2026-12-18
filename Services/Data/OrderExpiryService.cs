using TibiaMarche_WebApp.Services.Firebase;

namespace TibiaMarche_WebApp.Services.Data
{
    /// <summary>
    /// Background job (same style as ExchangeRateRefreshService): every minute, cancels the orders that were not
    /// paid within OrderService.PaymentTime (15 minutes), so their items go back to the store.
    ///
    /// Errors are logged and never escape, so the website keeps running. Like the exchange rates, this only runs
    /// while the web app is running; an order that expired while it was off is cancelled at the next start.
    /// </summary>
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
                    return;   // the app is shutting down
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Checking for expired orders failed. Trying again in a minute.");
                }
            }
            while (await WaitAsync(timer, stoppingToken));
        }

        /// <summary>Waits for the next tick; false when the app is shutting down.</summary>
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
