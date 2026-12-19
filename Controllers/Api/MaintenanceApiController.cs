using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TibiaMarche_WebApp.Models;
using TibiaMarche_WebApp.Services.Auth;
using TibiaMarche_WebApp.Services.Data;
using TibiaMarche_WebApp.Services.SiteMaintenance;

namespace TibiaMarche_WebApp.Controllers.Api
{
    /// <summary>
    /// W22: lets the Android admin Maintenance screen start and stop maintenance (the website admin page uses
    /// AdminController instead). The app sends the admin's Firebase ID token ("Authorization: Bearer ...").
    ///
    ///   POST /api/maintenance/start    admins: starts an emergency maintenance (5-minute countdown first)
    ///   POST /api/maintenance/stop     admins: stops the maintenance that is planned or running
    ///
    /// Answers 200 { "message": "..." }, or 400 { "error": "..." }. Without a login: 401; not an admin: 403.
    /// The website does the work (moves items, cancels orders); the app only sees the result in Firebase.
    /// Admins still get through while the site is in maintenance (MaintenanceMiddleware).
    /// </summary>
    [ApiController]
    [Route("api/maintenance")]
    [Authorize(Roles = Roles.Admin)]
    public class MaintenanceApiController : ControllerBase
    {
        private readonly MaintenanceService _maintenance;
        private readonly ICurrentUser _user;
        private readonly ILogger<MaintenanceApiController> _logger;

        public MaintenanceApiController(MaintenanceService maintenance, ICurrentUser user, ILogger<MaintenanceApiController> logger)
        {
            _maintenance = maintenance;
            _user = user;
            _logger = logger;
        }

        [HttpPost("start")]
        public async Task<IActionResult> Start(CancellationToken ct)
        {
            if (string.IsNullOrEmpty(_user.Uid))
            {
                return Unauthorized();
            }
            return await RunAsync(() => _maintenance.StartManualAsync(_user.Uid, ct));
        }

        [HttpPost("stop")]
        public async Task<IActionResult> Stop(CancellationToken ct)
        {
            return await RunAsync(() => _maintenance.StopAsync(ct));
        }

        private async Task<IActionResult> RunAsync(Func<Task<RepoResult>> action)
        {
            try
            {
                RepoResult result = await action();
                return result.Ok ? Ok(new { message = result.Message }) : BadRequest(new { error = result.Message });
            }
            catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException or System.Text.Json.JsonException)
            {
                _logger.LogError(ex, "API maintenance change failed");
                return StatusCode(StatusCodes.Status502BadGateway, new { error = "The database could not be reached. Nothing was changed." });
            }
        }
    }
}
