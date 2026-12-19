using Microsoft.Extensions.Options;
using TibiaMarche_WebApp.Services.Auth;
using TibiaMarche_WebApp.Services.Data;
using TibiaMarche_WebApp.Services.ExchangeRates;
using TibiaMarche_WebApp.Services.Firebase;
using Microsoft.AspNetCore.Authentication.Cookies;
using TibiaMarche_WebApp.Services.Email;
using TibiaMarche_WebApp.Services;
using TibiaMarche_WebApp.Services.Payments;
using TibiaMarche_WebApp.Services.SiteMaintenance;
using TibiaMarche_WebApp.Services.TibiaData;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddControllersWithViews();

// ===== Firebase Realtime Database (REST) =====
// DatabaseUrl comes from appsettings.json; ServiceAccountKeyPath from user-secrets only.
builder.Services.Configure<FirebaseOptions>(builder.Configuration.GetSection(FirebaseOptions.SectionName));
builder.Services.AddHttpClient(RealtimeDatabaseClient.HttpClientName);
builder.Services.AddSingleton<RealtimeDatabaseClient>();

// ===== Exchange rates (Frankfurter -> Realtime Database exchangeRates/latest) =====
builder.Services.Configure<ExchangeRateOptions>(builder.Configuration.GetSection(ExchangeRateOptions.SectionName));
builder.Services.AddHttpClient(FrankfurterClient.HttpClientName, (services, http) =>
{
    ExchangeRateOptions options = services.GetRequiredService<IOptions<ExchangeRateOptions>>().Value;
    http.BaseAddress = new Uri(options.FrankfurterBaseUrl.TrimEnd('/') + "/");
    http.Timeout = TimeSpan.FromSeconds(30);
});
builder.Services.AddSingleton<FrankfurterClient>();
builder.Services.AddSingleton<ExchangeRateService>();
builder.Services.AddHostedService<ExchangeRateRefreshService>();

// ===== Admin items, requests, account (B's cards) =====
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUser, CurrentUser>();
builder.Services.AddSingleton<ItemRepository>();
builder.Services.AddSingleton<RequestRepository>();
builder.Services.AddSingleton<SettingsRepository>();
// Item catalog (wwwroot/data/items.json): read once at startup, then kept in memory.
builder.Services.AddSingleton<ItemCatalog>();
// Store and cart: one of each per web request (they remember what they read during that request).
builder.Services.AddScoped<CartService>();
builder.Services.AddScoped<BuyerPrices>();
builder.Services.AddSingleton<IUserProfileService, UserProfileService>();
// W16: request emails. Host/Port/FromName from appsettings.json; Email:Username and Email:Password from user-secrets.
builder.Services.Configure<EmailOptions>(builder.Configuration.GetSection(EmailOptions.SectionName));
builder.Services.AddSingleton<IEmailService, SmtpEmailService>();
builder.Services.AddSingleton<RequestNotifier>();
// ===== Checkout and orders (orders/{id}, meta/nextOrderId) =====
// TibiaData checks the character names at checkout (https://api.tibiadata.com/v4/character/{name}).
builder.Services.AddHttpClient(TibiaDataClient.HttpClientName, http =>
{
    http.BaseAddress = new Uri("https://api.tibiadata.com/");
    http.Timeout = TimeSpan.FromSeconds(10);   // a slow TibiaData must not hold up checkout for long
});
builder.Services.AddSingleton<TibiaDataClient>();
builder.Services.AddSingleton<OrderRepository>();
// OrderService: checkout, cancel, MarkPaidAsync (Brett's Stripe code calls it), delivery, expiry.
builder.Services.AddSingleton<OrderService>();
// Every minute: cancel the orders that were not paid in time (their items go back to the store).
builder.Services.AddHostedService<OrderExpiryService>();

// ===== Maintenance mode (W22): daily 3:55 to 4:55 AM Montreal time, plus a manual emergency maintenance =====
// MaintenanceState: reads maintenance/current (cached a few seconds). MaintenanceService: starts, runs and ends it.
// The background service checks every 10 seconds; MaintenanceMiddleware (below) closes the site while it is active.
builder.Services.AddSingleton<MaintenanceState>();
builder.Services.AddSingleton<MaintenanceService>();
builder.Services.AddHostedService<MaintenanceBackgroundService>();

// ===== Stripe (W19) =====
// Stripe:SecretKey, Stripe:PublishableKey and Stripe:WebhookSecret come from dotnet user-secrets, never from appsettings.json.
builder.Services.Configure<StripeOptions>(builder.Configuration.GetSection(StripeOptions.SectionName));
builder.Services.AddSingleton<PaymentService>();
// W7: change password / change email go to the Firebase Auth REST API (typed HttpClient).
builder.Services.AddHttpClient<IFirebaseAuthService, FirebaseAuthService>();
// Login cookie. After Firebase says the email + password are good, we save the user's
// uid, email and role in an encrypted cookie. Then, on every page:
//   User.Identity.IsAuthenticated  -> is someone logged in?
//   User.IsInRole(Roles.Admin)     -> is it the admin?
//   [Authorize(Roles = Roles.Admin)] on a controller -> only admins can open it
// W15: one default scheme that picks the right login method per request. A request with an
// "Authorization: Bearer <Firebase ID token>" header (Android) is checked as a token; anything else uses
// the login cookie (website). Cookie sign-in/out stay explicit on the cookie scheme.
const string CookieOrTokenScheme = "CookieOrFirebaseToken";
builder.Services.AddAuthentication(options =>
    {
        options.DefaultScheme = CookieOrTokenScheme;
        options.DefaultSignInScheme = CookieAuthenticationDefaults.AuthenticationScheme;
        options.DefaultSignOutScheme = CookieAuthenticationDefaults.AuthenticationScheme;
    })
    .AddPolicyScheme(CookieOrTokenScheme, "Login cookie or Firebase ID token", options =>
    {
        options.ForwardDefaultSelector = context =>
        {
            string? header = context.Request.Headers.Authorization;
            return header != null && header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
                ? FirebaseTokenVerifier.Scheme
                : CookieAuthenticationDefaults.AuthenticationScheme;
        };
    })
    .AddCookie(options =>
    {
        options.LoginPath = "/Account/Login";   // not logged in -> login page (it adds ?ReturnUrl=...)
        options.AccessDeniedPath = "/";         // logged in but not allowed (a buyer on an admin page) -> home
        options.ExpireTimeSpan = TimeSpan.FromHours(8);
        options.SlidingExpiration = true;       // the 8 hours restart while the user is active
        options.Cookie.HttpOnly = true;         // JavaScript cannot read the cookie
        // W15: /api/* answers 401 / 403 instead of redirecting to the login page.
        options.Events.OnRedirectToLogin = context =>
        {
            if (context.Request.Path.StartsWithSegments("/api"))
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                return Task.CompletedTask;
            }
            context.Response.Redirect(context.RedirectUri);
            return Task.CompletedTask;
        };
        options.Events.OnRedirectToAccessDenied = context =>
        {
            if (context.Request.Path.StartsWithSegments("/api"))
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                return Task.CompletedTask;
            }
            context.Response.Redirect(context.RedirectUri);
            return Task.CompletedTask;
        };
    })
    .AddFirebaseBearer(builder.Configuration["Firebase:ProjectId"] ?? "tibimarche");

// UserRepository talks to Firebase (Auth + Realtime Database) with HttpClient (REST API).
builder.Services.AddHttpClient<UserRepository>();

var app = builder.Build();

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

// Development: the Android emulator calls /api over plain http (http://10.0.2.2:5065), which a redirect to https would break.
if (!app.Environment.IsDevelopment())
{
    app.UseHttpsRedirection();
}
app.UseRouting();

app.UseAuthentication();   // reads the login cookie (must be BEFORE UseAuthorization)
app.UseMiddleware<MaintenanceMiddleware>();   // W22: while maintenance is active, only admins, login and the Stripe webhook get through
app.UseAuthorization();

app.MapStaticAssets();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();

app.Run();