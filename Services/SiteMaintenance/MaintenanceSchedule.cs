namespace TibiaMarche_WebApp.Services.SiteMaintenance
{
    /// <summary>
    /// W22: when the daily maintenance happens. Every number lives here, in one place (change them here only).
    ///
    /// The daily window is 3:55 to 4:55 AM Montreal time (the Eastern time zone). It covers the Tibia server save
    /// (4:00 to 4:15 AM Montreal time). A countdown banner shows for <see cref="WarningTime"/> before it starts.
    /// </summary>
    public static class MaintenanceSchedule
    {
        /// <summary>How long before the start the countdown banner appears (buyers use it to check out).</summary>
        public static readonly TimeSpan WarningTime = TimeSpan.FromMinutes(5);

        /// <summary>Daily start, local time in <see cref="Zone"/>.</summary>
        public static readonly TimeSpan DailyStart = new TimeSpan(3, 55, 0);

        /// <summary>Daily end, local time in <see cref="Zone"/>.</summary>
        public static readonly TimeSpan DailyEnd = new TimeSpan(4, 55, 0);

        /// <summary>Montreal time = Eastern time. "America/Toronto" on every OS that knows the IANA names, else the Windows name.</summary>
        public static readonly TimeZoneInfo Zone = FindZone();

        /// <summary>Today's date in Montreal time, as text (yyyy-MM-dd). Used to start the daily window only once per day.</summary>
        public static string TodayKey(long nowMs)
        {
            return LocalDate(nowMs).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        }

        /// <summary>The daily window that belongs to the local date of <paramref name="nowMs"/>: when its countdown starts, when it starts and when it ends (Unix ms, UTC).</summary>
        public static (long WarningAt, long StartsAt, long EndsAt) DailyWindowFor(long nowMs)
        {
            DateTime date = LocalDate(nowMs);
            long startsAt = ToUtcMs(date + DailyStart);
            long endsAt = ToUtcMs(date + DailyEnd);
            return (startsAt - (long)WarningTime.TotalMilliseconds, startsAt, endsAt);
        }

        /// <summary>Text such as "4:55 AM" for a moment, in Montreal time (for the maintenance page).</summary>
        public static string LocalTimeText(long ms)
        {
            DateTime local = TimeZoneInfo.ConvertTimeFromUtc(DateTimeOffset.FromUnixTimeMilliseconds(ms).UtcDateTime, Zone);
            return local.ToString("h:mm tt", System.Globalization.CultureInfo.InvariantCulture);
        }

        private static DateTime LocalDate(long nowMs)
        {
            DateTime utc = DateTimeOffset.FromUnixTimeMilliseconds(nowMs).UtcDateTime;
            return TimeZoneInfo.ConvertTimeFromUtc(utc, Zone).Date;
        }

        private static long ToUtcMs(DateTime localUnspecified)
        {
            DateTime utc = TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(localUnspecified, DateTimeKind.Unspecified), Zone);
            return new DateTimeOffset(utc, TimeSpan.Zero).ToUnixTimeMilliseconds();
        }

        private static TimeZoneInfo FindZone()
        {
            try
            {
                return TimeZoneInfo.FindSystemTimeZoneById("America/Toronto");
            }
            catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
            {
                return TimeZoneInfo.FindSystemTimeZoneById("Eastern Standard Time");
            }
        }
    }
}
