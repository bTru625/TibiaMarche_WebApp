using System.Net.Http.Json;
using System.Text.Json;

namespace TibiaMarche_WebApp.Services.Auth
{
    /// <summary>
    /// Real <see cref="IFirebaseAuthService"/> on the Firebase Auth REST API (replaces StubFirebaseAuthService, W7).
    ///
    /// Firebase only accepts a password or email change from a recent sign-in, so both methods first sign in
    /// again with the current password (signInWithPassword) and use the fresh ID token for the change.
    ///  - Password: accounts:update with the new password.
    ///  - Email: accounts:sendOobCode with VERIFY_AND_CHANGE_EMAIL. A confirmation link goes to the NEW address
    ///    and the email changes only after it is clicked (a direct change is refused by newer Firebase projects).
    /// Uses the same web API key as login (Firebase:ApiKey), so nothing new has to be configured.
    /// </summary>
    public class FirebaseAuthService : IFirebaseAuthService
    {
        private const string AuthBaseUrl = "https://identitytoolkit.googleapis.com/v1/accounts:";
        private const int MinPasswordLength = 6;

        private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

        private readonly HttpClient _http;
        private readonly string _apiKey;

        public FirebaseAuthService(HttpClient http, IConfiguration config)
        {
            _http = http;
            _apiKey = config["Firebase:ApiKey"]
                ?? throw new InvalidOperationException("Firebase:ApiKey is missing in the configuration");
        }

        public async Task<AuthResult> ChangePasswordAsync(string email, string oldPassword, string newPassword)
        {
            if (newPassword.Length < MinPasswordLength)
            {
                return new AuthResult(false, $"The new password must be at least {MinPasswordLength} characters.");
            }

            try
            {
                string idToken = await SignInAsync(email, oldPassword);
                using JsonDocument ignored = await PostAsync("update", new { idToken, password = newPassword, returnSecureToken = false });
                return new AuthResult(true, "Password updated.");
            }
            catch (AuthException e)
            {
                return new AuthResult(false, e.Message);
            }
            catch (HttpRequestException)
            {
                return new AuthResult(false, "No internet connection. Try again.");
            }
        }

        public async Task<AuthResult> ChangeEmailAsync(string email, string password, string newEmail)
        {
            string target = newEmail.Trim().ToLowerInvariant();

            try
            {
                string idToken = await SignInAsync(email, password);
                using JsonDocument ignored = await PostAsync("sendOobCode", new { requestType = "VERIFY_AND_CHANGE_EMAIL", idToken, newEmail = target });
                return new AuthResult(true,
                    $"We sent a confirmation link to {target}. Your email changes after you confirm it.",
                    RequiresEmailVerification: true);
            }
            catch (AuthException e)
            {
                return new AuthResult(false, e.Message);
            }
            catch (HttpRequestException)
            {
                return new AuthResult(false, "No internet connection. Try again.");
            }
        }

        // ---------------------------------------------------------------- helpers

        /// <summary>Signs in again with the current password and returns a fresh ID token.</summary>
        private async Task<string> SignInAsync(string email, string password)
        {
            using JsonDocument doc = await PostAsync("signInWithPassword",
                new { email = email.Trim().ToLowerInvariant(), password, returnSecureToken = true }, signingIn: true);
            return doc.RootElement.GetProperty("idToken").GetString()
                ?? throw new AuthException("Something went wrong. Try again.");
        }

        /// <summary>POST to accounts:{action}. Throws <see cref="AuthException"/> with a friendly message on a Firebase error.</summary>
        private async Task<JsonDocument> PostAsync(string action, object body, bool signingIn = false)
        {
            HttpResponseMessage response = await _http.PostAsJsonAsync($"{AuthBaseUrl}{action}?key={_apiKey}", body, JsonOptions);
            string json = await response.Content.ReadAsStringAsync();
            if (!response.IsSuccessStatusCode)
            {
                throw new AuthException(MessageFor(ReadErrorCode(json), signingIn));
            }
            return JsonDocument.Parse(string.IsNullOrWhiteSpace(json) ? "{}" : json);
        }

        /// <summary>Firebase Auth errors look like { "error": { "code": 400, "message": "EMAIL_EXISTS" } }.</summary>
        private static string ReadErrorCode(string json)
        {
            try
            {
                using JsonDocument doc = JsonDocument.Parse(json);
                return doc.RootElement.GetProperty("error").GetProperty("message").GetString() ?? "";
            }
            catch (Exception)
            {
                return "";
            }
        }

        /// <summary>Friendly text for a Firebase error code; never shows Firebase's raw text.</summary>
        private static string MessageFor(string code, bool signingIn)
        {
            if (code.StartsWith("INVALID_LOGIN_CREDENTIALS") || code.StartsWith("INVALID_PASSWORD")
                || code.StartsWith("EMAIL_NOT_FOUND"))
                return signingIn ? "The current password is incorrect." : "Something went wrong. Try again.";
            if (code.StartsWith("WEAK_PASSWORD"))
                return $"The new password must be at least {MinPasswordLength} characters.";
            if (code.StartsWith("EMAIL_EXISTS"))
                return "That email address is already in use.";
            if (code.StartsWith("INVALID_EMAIL") || code.StartsWith("INVALID_NEW_EMAIL"))
                return "Enter a valid email address.";
            if (code.StartsWith("USER_DISABLED"))
                return "This account was disabled. Contact the administrator.";
            if (code.StartsWith("TOO_MANY_ATTEMPTS_TRY_LATER"))
                return "Too many attempts. Wait a few minutes and try again.";
            if (code.StartsWith("CREDENTIAL_TOO_OLD_LOGIN_AGAIN") || code.StartsWith("TOKEN_EXPIRED"))
                return "Please log out and log in again, then try once more.";
            if (code.StartsWith("OPERATION_NOT_ALLOWED") || code.StartsWith("CONFIGURATION_NOT_FOUND"))
                return "Email/Password sign-in is not enabled in Firebase Authentication.";
            return "Something went wrong. Try again.";
        }

        private sealed class AuthException : Exception
        {
            public AuthException(string message) : base(message)
            {
            }
        }
    }
}
