using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;
using TibiaMarche_WebApp.Models;

namespace TibiaMarche_WebApp.Controllers
{
    /// <summary>
    /// TODO(DEV ONLY - DELETE BEFORE RELEASE, task W26): W15 test endpoint. GET /api/dev/whoami says who the
    /// server thinks is calling, whether by login cookie or by Firebase ID token. [Authorize] makes a missing,
    /// expired or wrong-project token a 401. Only answers in
    /// Development. Used by the "DEV: Account type" box on the Account page and by curl/Postman.
    /// </summary>
    [ApiController]
    [Route("api/dev")]
    [Authorize]
    public class DevApiController : ControllerBase
    {
        private readonly IWebHostEnvironment _environment;

        public DevApiController(IWebHostEnvironment environment)
        {
            _environment = environment;
        }

        /// <summary>
        /// W15 test for admin-only API calls. [Authorize(Roles = Roles.Admin)] is the same check the real
        /// admin API endpoints (W16 notify, W31) will use: it works for the login cookie and for a Firebase ID
        /// token. An admin gets 200, a buyer gets 403 (the cookie events in Program.cs turn the redirect into
        /// a 403 for /api), a missing or bad token gets 401.
        /// </summary>
        [HttpGet("admin-ping")]
        [Authorize(Roles = Roles.Admin)]
        public IActionResult AdminPing()
        {
            if (!_environment.IsDevelopment())
            {
                return NotFound();
            }

            return Ok(new { ok = true, uid = User.FindFirstValue(ClaimTypes.NameIdentifier) });
        }

        [HttpGet("whoami")]
        public IActionResult WhoAmI()
        {
            if (!_environment.IsDevelopment())
            {
                return NotFound();
            }

            string? header = Request.Headers.Authorization;
            bool bearer = header != null && header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase);

            return Ok(new
            {
                uid = User.FindFirstValue(ClaimTypes.NameIdentifier),
                email = User.FindFirstValue(ClaimTypes.Email),
                role = User.FindFirstValue(ClaimTypes.Role),
                via = bearer ? "Firebase ID token" : "login cookie"
            });
        }
    }
}
