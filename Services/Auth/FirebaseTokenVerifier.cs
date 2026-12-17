using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using TibiaMarche_WebApp.Models;
using TibiaMarche_WebApp.Services.Firebase;

namespace TibiaMarche_WebApp.Services.Auth
{
    /// <summary>
    /// W15: lets the Android app call /api/* with its Firebase ID token ("Authorization: Bearer ...").
    ///
    /// What gets checked on every call (by the JwtBearer handler, using Firebase's public keys, which it
    /// downloads and caches for us): the signature, that the token has not expired, that it was issued for
    /// OUR Firebase project (issuer https://securetoken.google.com/{projectId}, audience {projectId}).
    /// Anything else is a 401.
    ///
    /// The token does not say what role the user has, so after the token is accepted we read
    /// users/{uid}/role from the Realtime Database (with the service account) and build the same claims the
    /// login cookie has: ClaimTypes.NameIdentifier (uid), ClaimTypes.Email, ClaimTypes.Role (Roles.Admin or
    /// Roles.Buyer). Because the claims match, ICurrentUser and the role checks work the same for both.
    /// </summary>
    public static class FirebaseTokenVerifier
    {
        /// <summary>Name of the Bearer-token authentication scheme.</summary>
        public const string Scheme = "FirebaseBearer";

        /// <summary>Registers the Bearer-token scheme. Call it on the AuthenticationBuilder in Program.cs.</summary>
        public static AuthenticationBuilder AddFirebaseBearer(this AuthenticationBuilder builder, string projectId)
        {
            string issuer = $"https://securetoken.google.com/{projectId}";

            return builder.AddJwtBearer(Scheme, options =>
            {
                options.Authority = issuer;          // where the signing keys come from
                options.MapInboundClaims = false;    // keep Firebase's own claim names ("sub", "email")
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = issuer,
                    ValidateAudience = true,
                    ValidAudience = projectId,
                    ValidateLifetime = true,
                    ClockSkew = TimeSpan.FromMinutes(1)
                };
                options.Events = new JwtBearerEvents
                {
                    OnTokenValidated = AddRoleAsync
                };
            });
        }

        // Runs after the token itself is accepted. context.Fail(...) turns the call into a 401.
        private static async Task AddRoleAsync(TokenValidatedContext context)
        {
            ClaimsPrincipal? token = context.Principal;
            string? uid = token?.FindFirstValue("sub");
            if (string.IsNullOrEmpty(uid))
            {
                context.Fail("The token has no user id.");
                return;
            }

            RealtimeDatabaseClient db = context.HttpContext.RequestServices.GetRequiredService<RealtimeDatabaseClient>();
            if (!db.IsConfigured)
            {
                context.Fail("The server cannot look up the user's role (Firebase service account key is not set).");
                return;
            }

            string? role;
            try
            {
                string? stored = await db.GetAsync<string>($"users/{uid}/role", context.HttpContext.RequestAborted);
                role = NormaliseRole(stored);
            }
            catch (HttpRequestException)
            {
                context.Fail("The user's role could not be read.");
                return;
            }
            if (role == null)
            {
                context.Fail("This user has no valid role.");
                return;
            }

            var claims = new List<Claim>
            {
                new Claim(ClaimTypes.NameIdentifier, uid),
                new Claim(ClaimTypes.Role, role)
            };
            string? email = token!.FindFirstValue("email");
            if (!string.IsNullOrEmpty(email))
            {
                claims.Add(new Claim(ClaimTypes.Email, email));
            }

            context.Principal = new ClaimsPrincipal(new ClaimsIdentity(claims, Scheme));
        }

        // The database holds "ADMIN" / "BUYER"; accept any casing and return the Roles constant.
        private static string? NormaliseRole(string? stored)
        {
            if (string.Equals(stored, Roles.Admin, StringComparison.OrdinalIgnoreCase)) return Roles.Admin;
            if (string.Equals(stored, Roles.Buyer, StringComparison.OrdinalIgnoreCase)) return Roles.Buyer;
            return null;
        }
    }
}
