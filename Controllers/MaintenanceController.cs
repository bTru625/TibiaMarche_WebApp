using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TibiaMarche_WebApp.Services.SiteMaintenance;

namespace TibiaMarche_WebApp.Controllers
{
    /// <summary>
    /// W22: the public "site is under maintenance" page (/Maintenance) and the status the countdown banner reads
    /// (/Maintenance/Status, JSON). Both are open to everyone, also while the rest of the site is closed
    /// (MaintenanceMiddleware lets /Maintenance through). The Android app can read the same /Maintenance/Status later.
    /// </summary>
    [AllowAnonymous]
    public class MaintenanceController : Controller
    {
        private readonly MaintenanceState _maintenance;

        public MaintenanceController(MaintenanceState maintenance)
        {
            _maintenance = maintenance;
        }

        // The page buyers and visitors see while maintenance is active. When it is not, go home.
        [HttpGet]
        public async Task<IActionResult> Index()
        {
            MaintenanceStatus status = await _maintenance.GetAsync(HttpContext.RequestAborted);
            if (!status.IsActive)
            {
                return RedirectToAction("Index", "Home");
            }

            ViewData["Title"] = "Under maintenance";
            ViewData["MaintenancePage"] = true;
            long? endsAt = status.Window?.EndsAt;
            ViewData["BackAt"] = endsAt == null ? null : MaintenanceSchedule.LocalTimeText(endsAt.Value);
            return View();
        }

        // JSON for the banner: { phase: none|warning|active, kind: daily|manual|null, warningAt, startsAt, endsAt, now }.
        [HttpGet]
        public async Task<IActionResult> Status()
        {
            MaintenanceStatus status = await _maintenance.GetAsync(HttpContext.RequestAborted);
            Response.Headers.CacheControl = "no-store";
            return Json(new
            {
                phase = status.Phase.ToString().ToLowerInvariant(),
                kind = status.Window?.Kind.ToLowerInvariant(),
                warningAt = status.Window?.WarningAt,
                startsAt = status.Window?.StartsAt,
                endsAt = status.Window?.EndsAt,
                now = status.NowMs
            });
        }
    }
}
