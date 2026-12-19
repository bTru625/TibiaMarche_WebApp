using System.Text.Json;
using TibiaMarche_WebApp.Models;
using TibiaMarche_WebApp.Services.Data;
using TibiaMarche_WebApp.Services.Firebase;

namespace TibiaMarche_WebApp.Services.SiteMaintenance
{
    /// <summary>
    /// W22: starts, runs and ends the maintenance. MaintenanceBackgroundService calls <see cref="TickAsync"/> every
    /// few seconds; the admin page calls <see cref="StartManualAsync"/> and <see cref="StopAsync"/>.
    ///
    /// What each moment does to the data:
    ///   Daily window created (3:50 AM)   nothing yet: only the countdown banner shows
    ///   Manual start                      Warning for 5 minutes: Available items that are NOT in a cart go to Maintenance now
    ///   Maintenance starts                every order waiting for payment is cancelled (its Stripe payment too), every cart is emptied,
    ///                                     every Available item goes to Maintenance
    ///   Maintenance ends                  every Maintenance item goes back to Available (so nothing stays in a cart forever)
    /// Sold, Delivered and On Hold items are never touched.
    ///
    /// Every step is safe to repeat, so the same work is redone about once a minute while maintenance is on: that
    /// catches an order or an item that slipped in at the exact moment maintenance started.
    ///
    /// Like the exchange rates and order expiry, this only runs while the web app is running. If the app was off when a
    /// window should have started, nothing happens until the next one; a window that is already running is picked up again.
    /// </summary>
    public class MaintenanceService
    {
        private const string LastDailyPath = "maintenance/lastDailyDate";
        public const string CancelReason = "Site maintenance started";
        private static readonly long RepeatEveryMs = 60_000;

        private readonly RealtimeDatabaseClient _db;
        private readonly MaintenanceState _state;
        private readonly ItemRepository _items;
        private readonly OrderRepository _orderData;
        private readonly OrderService _orders;
        private readonly ILogger<MaintenanceService> _logger;

        private readonly SemaphoreSlim _gate = new(1, 1);
        private string? _doneKey;       // "startsAt:phase" of the last pass
        private long _doneAtMs;

        public MaintenanceService(
            RealtimeDatabaseClient db,
            MaintenanceState state,
            ItemRepository items,
            OrderRepository orderData,
            OrderService orders,
            ILogger<MaintenanceService> logger)
        {
            _db = db;
            _state = state;
            _items = items;
            _orderData = orderData;
            _orders = orders;
            _logger = logger;
        }

        // ===================== The scheduler's tick =====================

        public async Task TickAsync(CancellationToken ct)
        {
            if (!_db.IsConfigured)
            {
                return;
            }

            await _gate.WaitAsync(ct);
            try
            {
                long now = MaintenanceState.NowMs();
                MaintenanceWindow? window = await _db.GetAsync<MaintenanceWindow>(MaintenanceState.CurrentPath, ct);
                _state.Remember(window);

                if (window == null)
                {
                    window = await TryStartDailyAsync(now, ct);
                    if (window == null)
                    {
                        return;
                    }
                }

                if (window.EndsAt != null && now >= window.EndsAt.Value)
                {
                    await EndAsync(ct);
                    return;
                }

                await EnforceAsync(MaintenanceStatus.Compute(window, now), ct);
            }
            finally
            {
                _gate.Release();
            }
        }

        /// <summary>From 3:50 AM Montreal time (the countdown) until 4:55 AM, creates today's daily window once.</summary>
        private async Task<MaintenanceWindow?> TryStartDailyAsync(long now, CancellationToken ct)
        {
            (long warningAt, long startsAt, long endsAt) = MaintenanceSchedule.DailyWindowFor(now);
            if (now < warningAt || now >= endsAt)
            {
                return null;
            }

            string today = MaintenanceSchedule.TodayKey(now);
            string? last = await _db.GetAsync<string>(LastDailyPath, ct);
            if (last == today)
            {
                return null;   // today's window already ran (or an admin stopped it early)
            }

            // Write it only if nobody created a window in the meantime.
            (MaintenanceWindow? existing, string? etag) = await _db.GetWithETagAsync<MaintenanceWindow>(MaintenanceState.CurrentPath, ct);
            if (existing != null)
            {
                return existing;
            }
            if (etag == null)
            {
                return null;
            }

            var window = new MaintenanceWindow
            {
                Kind = MaintenanceWindow.DailyKind,
                WarningAt = warningAt,
                StartsAt = startsAt,
                EndsAt = endsAt
            };
            if (!await _db.PutIfMatchAsync(MaintenanceState.CurrentPath, window, etag, ct))
            {
                return null;
            }
            await _db.PutAsync(LastDailyPath, today, ct);
            _state.Remember(window);
            _logger.LogInformation("Daily maintenance scheduled: starts {Start}, ends {End} (Montreal time).",
                MaintenanceSchedule.LocalTimeText(startsAt), MaintenanceSchedule.LocalTimeText(endsAt));
            return window;
        }

        // ===================== Admin: manual maintenance =====================

        /// <summary>Starts a manual (emergency) maintenance: the 5-minute warning first, then it runs until an admin stops it.</summary>
        public async Task<RepoResult> StartManualAsync(string adminUid, CancellationToken ct = default)
        {
            if (!_db.IsConfigured)
            {
                return new RepoResult(false, "The database is not connected, so maintenance can't be started.");
            }

            await _gate.WaitAsync(ct);
            try
            {
                (MaintenanceWindow? existing, string? etag) = await _db.GetWithETagAsync<MaintenanceWindow>(MaintenanceState.CurrentPath, ct);
                if (existing != null)
                {
                    return new RepoResult(false, "Maintenance is already scheduled or running. Stop it first.");
                }
                if (etag == null)
                {
                    return new RepoResult(false, "Could not start maintenance. Please try again.");
                }

                long now = MaintenanceState.NowMs();
                var window = new MaintenanceWindow
                {
                    Kind = MaintenanceWindow.ManualKind,
                    WarningAt = now,
                    StartsAt = now + (long)MaintenanceSchedule.WarningTime.TotalMilliseconds,
                    EndsAt = null,
                    StartedBy = adminUid
                };
                if (!await _db.PutIfMatchAsync(MaintenanceState.CurrentPath, window, etag, ct))
                {
                    return new RepoResult(false, "Maintenance was just changed by someone else. Please check and try again.");
                }
                _state.Remember(window);
                _logger.LogWarning("Manual maintenance started by admin {Admin}; the site goes into maintenance in 5 minutes.", adminUid);

                // Available items nobody has in a cart go to Maintenance right away.
                await EnforceAsync(MaintenanceStatus.Compute(window, now), ct);
                return new RepoResult(true, "Maintenance starts in 5 minutes. Items that are not in a cart are in Maintenance already.");
            }
            finally
            {
                _gate.Release();
            }
        }

        /// <summary>Stops the maintenance (manual or daily, even in the countdown). Items go back to Available.</summary>
        public async Task<RepoResult> StopAsync(CancellationToken ct = default)
        {
            if (!_db.IsConfigured)
            {
                return new RepoResult(false, "The database is not connected.");
            }

            await _gate.WaitAsync(ct);
            try
            {
                MaintenanceWindow? window = await _db.GetAsync<MaintenanceWindow>(MaintenanceState.CurrentPath, ct);
                if (window == null)
                {
                    return new RepoResult(false, "There is no maintenance to stop.");
                }

                long now = MaintenanceState.NowMs();
                // Stopping ends it for today: the daily window must not start again after this. A manual maintenance stopped
                // inside the daily hours counts the same; one stopped before the daily countdown does not.
                (_, long dailyStart, long dailyEnd) = MaintenanceSchedule.DailyWindowFor(now);
                if (!window.IsManual || (now >= dailyStart && now < dailyEnd))
                {
                    await _db.PutAsync(LastDailyPath, MaintenanceSchedule.TodayKey(now), ct);
                }

                await EndAsync(ct);
                _logger.LogWarning("Maintenance ({Kind}) stopped by an admin.", window.Kind);
                return new RepoResult(true, "Maintenance stopped. The site is open again.");
            }
            finally
            {
                _gate.Release();
            }
        }

        // ===================== What maintenance does to the data =====================

        private async Task EnforceAsync(MaintenanceStatus status, CancellationToken ct)
        {
            MaintenanceWindow window = status.Window!;
            string key = $"{window.StartsAt}:{status.Phase}";
            if (key == _doneKey && status.NowMs - _doneAtMs < RepeatEveryMs)
            {
                return;
            }

            if (status.Phase == MaintenancePhase.Active)
            {
                int cancelled = await CancelPendingOrdersAsync(ct);
                await EmptyCartsAsync(ct);
                int moved = await MoveAvailableToMaintenanceAsync(null, ct);
                if (key != _doneKey || cancelled > 0 || moved > 0)
                {
                    _logger.LogInformation("Maintenance is on: {Cancelled} order(s) cancelled, {Moved} item(s) moved to Maintenance.", cancelled, moved);
                }
            }
            else if (status.Phase == MaintenancePhase.Warning && window.IsManual)
            {
                HashSet<int> inCarts = await ReadCartKeysAsync(ct);
                int moved = await MoveAvailableToMaintenanceAsync(inCarts, ct);
                if (key != _doneKey || moved > 0)
                {
                    _logger.LogInformation("Manual maintenance countdown: {Moved} item(s) not in a cart moved to Maintenance.", moved);
                }
            }
            // The daily countdown changes no data.

            _doneKey = key;
            _doneAtMs = status.NowMs;
        }

        /// <summary>Cancels every order waiting for payment (the Stripe payment is cancelled too). Returns how many.</summary>
        private async Task<int> CancelPendingOrdersAsync(CancellationToken ct)
        {
            int cancelled = 0;
            List<OrderRecord> orders = await _orderData.GetAllAsync(ct);
            foreach (OrderRecord order in orders.Where(o => o.Status == OrderStatus.PendingPayment))
            {
                RepoResult result = await _orders.CancelAsync(order.OrderId, order.BuyerId, CancelReason, ct);
                if (result.Ok)
                {
                    cancelled++;
                }
            }
            return cancelled;
        }

        /// <summary>Available -> Maintenance, except the ids in <paramref name="keep"/> (items in a cart during a manual countdown).</summary>
        private async Task<int> MoveAvailableToMaintenanceAsync(HashSet<int>? keep, CancellationToken ct)
        {
            int moved = 0;
            foreach (ItemRecord item in await _items.GetAllAsync(ct))
            {
                if (item.Status != Status.Available || (keep != null && keep.Contains(item.Id)))
                {
                    continue;
                }
                RepoResult result = await _items.UpdateAsync(item.Id, current =>
                {
                    if (current.Status != Status.Available)
                    {
                        return "changed meanwhile";
                    }
                    current.Status = Status.Maintenance;
                    return null;
                }, "Moved to Maintenance.", ct);
                if (result.Ok)
                {
                    moved++;
                }
            }
            return moved;
        }

        /// <summary>Maintenance -> Available for every item, then removes the window. Sold, Delivered and On Hold are untouched.</summary>
        private async Task EndAsync(CancellationToken ct)
        {
            int released = 0;
            foreach (ItemRecord item in await _items.GetAllAsync(ct))
            {
                if (item.Status != Status.Maintenance)
                {
                    continue;
                }
                RepoResult result = await _items.UpdateAsync(item.Id, current =>
                {
                    if (current.Status != Status.Maintenance)
                    {
                        return "changed meanwhile";
                    }
                    current.Status = Status.Available;
                    return null;
                }, "Available again.", ct);
                if (result.Ok)
                {
                    released++;
                }
            }

            // The window is removed last: if something failed above, the next tick tries again.
            await _db.DeleteAsync(MaintenanceState.CurrentPath, ct);
            _state.Remember(null);
            _doneKey = null;
            _logger.LogInformation("Maintenance ended: {Released} item(s) are Available again.", released);
        }

        // ===================== Carts (users/{uid}/cart/{itemId} = true; the Android app uses the same path) =====================

        private async Task EmptyCartsAsync(CancellationToken ct)
        {
            JsonElement users = await _db.GetAsync<JsonElement>("users", ct);
            if (users.ValueKind != JsonValueKind.Object)
            {
                return;
            }
            foreach (JsonProperty user in users.EnumerateObject())
            {
                if (user.Value.ValueKind == JsonValueKind.Object && user.Value.TryGetProperty("cart", out _))
                {
                    await _db.DeleteAsync($"users/{user.Name}/cart", ct);
                }
            }
        }

        private async Task<HashSet<int>> ReadCartKeysAsync(CancellationToken ct)
        {
            var keys = new HashSet<int>();
            JsonElement users = await _db.GetAsync<JsonElement>("users", ct);
            if (users.ValueKind != JsonValueKind.Object)
            {
                return keys;
            }
            foreach (JsonProperty user in users.EnumerateObject())
            {
                if (user.Value.ValueKind != JsonValueKind.Object || !user.Value.TryGetProperty("cart", out JsonElement cart))
                {
                    continue;
                }
                if (cart.ValueKind == JsonValueKind.Object)
                {
                    foreach (JsonProperty entry in cart.EnumerateObject())
                    {
                        if (int.TryParse(entry.Name, out int id))
                        {
                            keys.Add(id);
                        }
                    }
                }
                else if (cart.ValueKind == JsonValueKind.Array)
                {
                    // Firebase answers an array when the keys are 0, 1, 2...; null entries are the missing keys.
                    int index = 0;
                    foreach (JsonElement entry in cart.EnumerateArray())
                    {
                        if (entry.ValueKind != JsonValueKind.Null)
                        {
                            keys.Add(index);
                        }
                        index++;
                    }
                }
            }
            return keys;
        }
    }
}
