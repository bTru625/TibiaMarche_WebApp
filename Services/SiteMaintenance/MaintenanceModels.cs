using System.Text.Json.Serialization;

namespace TibiaMarche_WebApp.Services.SiteMaintenance
{
    /// <summary>
    /// The maintenance that is planned or running, stored at maintenance/current in the Realtime Database
    /// (nothing is stored there when there is no maintenance). Times are Unix milliseconds, UTC.
    ///
    ///   now before StartsAt                 Warning: the countdown banner shows, buyers can still check out
    ///   StartsAt until EndsAt               Active:  the site shows the maintenance page (admins excepted)
    ///   EndsAt is null (manual)             Active until an admin presses Stop
    /// </summary>
    public class MaintenanceWindow
    {
        public const string DailyKind = "Daily";
        public const string ManualKind = "Manual";

        /// <summary>"Daily" (automatic) or "Manual" (an admin started it).</summary>
        public string Kind { get; set; } = DailyKind;

        /// <summary>When the countdown started.</summary>
        public long WarningAt { get; set; }

        /// <summary>When the site goes into maintenance.</summary>
        public long StartsAt { get; set; }

        /// <summary>When maintenance ends by itself. Null for a manual maintenance (an admin stops it).</summary>
        public long? EndsAt { get; set; }

        /// <summary>The admin (uid) who started a manual maintenance.</summary>
        public string? StartedBy { get; set; }

        /// <summary>Not stored: worked out from <see cref="Kind"/>.</summary>
        [JsonIgnore]
        public bool IsManual => Kind == ManualKind;
    }

    public enum MaintenancePhase
    {
        None,
        Warning,
        Active
    }

    /// <summary>What the site looks like at one moment: the phase worked out from the clock and the stored window.</summary>
    public class MaintenanceStatus
    {
        public MaintenancePhase Phase { get; init; }
        public MaintenanceWindow? Window { get; init; }
        public long NowMs { get; init; }

        public bool IsActive => Phase == MaintenancePhase.Active;

        /// <summary>
        /// True when items that are not in a cart must already be in Maintenance: a manual maintenance during its
        /// 5-minute warning, or any maintenance once it is active.
        /// </summary>
        public bool ItemsAreHeld => Phase == MaintenancePhase.Active
            || (Phase == MaintenancePhase.Warning && Window is { IsManual: true });

        public static MaintenanceStatus Compute(MaintenanceWindow? window, long nowMs)
        {
            if (window == null)
            {
                return new MaintenanceStatus { Phase = MaintenancePhase.None, NowMs = nowMs };
            }
            MaintenancePhase phase;
            if (nowMs < window.StartsAt)
            {
                phase = MaintenancePhase.Warning;
            }
            else if (window.EndsAt == null || nowMs < window.EndsAt.Value)
            {
                phase = MaintenancePhase.Active;
            }
            else
            {
                phase = MaintenancePhase.None;   // over; MaintenanceService ends it on its next tick
            }
            return new MaintenanceStatus { Phase = phase, Window = phase == MaintenancePhase.None ? null : window, NowMs = nowMs };
        }
    }
}
