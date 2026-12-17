using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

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
