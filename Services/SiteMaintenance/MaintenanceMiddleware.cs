using TibiaMarche_WebApp.Models;

namespace TibiaMarche_WebApp.Services.SiteMaintenance
{
    /// <summary>
    /// W22: while maintenance is Active, every page redirects to /Maintenance ("The site is under maintenance for today"),
    /// and every /api call answers 503. Still working:
    ///   - admins (every page, so they can see and stop the maintenance),
    ///   - the login page (and log out),
    ///   - the Stripe webhook (a payment that completes right at the cut-off is still recorded),
    ///   - /Maintenance itself (the page and its status), and static files (css, js, images).
    /// Runs after authentication so it knows who is asking.
    /// </summary>
    public class MaintenanceMiddleware
    {
        private readonly RequestDelegate _next;

        public MaintenanceMiddleware(RequestDelegate next)
        {
            _next = next;
        }

        public async Task InvokeAsync(HttpContext context, MaintenanceState maintenance)
        {
            MaintenanceStatus status = await maintenance.GetAsync(context.RequestAborted);
            if (!status.IsActive || IsAllowed(context))
            {
                await _next(context);
                return;
            }

            if (context.Request.Path.StartsWithSegments("/api"))
            {
                context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
                await context.Response.WriteAsJsonAsync(new
                {
                    error = "The site is under maintenance. Please try again later.",
                    maintenance = true,
                    endsAt = status.Window?.EndsAt
                });
                return;
            }

            context.Response.Redirect("/Maintenance");
        }

        private static bool IsAllowed(HttpContext context)
        {
            if (context.User.Identity?.IsAuthenticated == true && context.User.IsInRole(Roles.Admin))
            {
                return true;
            }

            PathString path = context.Request.Path;
            return Path.HasExtension(path.Value)                    // css, js, images, fonts
                || path.StartsWithSegments("/Maintenance", StringComparison.OrdinalIgnoreCase)
                || path.StartsWithSegments("/Account/Login", StringComparison.OrdinalIgnoreCase)
                || path.StartsWithSegments("/Account/Logout", StringComparison.OrdinalIgnoreCase)
                || path.StartsWithSegments("/api/stripe/webhook", StringComparison.OrdinalIgnoreCase);
        }
    }
}
