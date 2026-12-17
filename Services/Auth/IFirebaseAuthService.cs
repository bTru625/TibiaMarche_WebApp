namespace TibiaMarche_WebApp.Services.Auth
{
    /// <summary>Result of an account change. Message is shown to the user as is, so keep it friendly.</summary>
    public record AuthResult(bool Success, string Message, bool RequiresEmailVerification = false);

    /// <summary>
    /// Password and email changes for the signed-in user (Account page).
    /// <see cref="FirebaseAuthService"/> is the implementation (Firebase Auth REST API).
    /// </summary>
    public interface IFirebaseAuthService
    {
        Task<AuthResult> ChangePasswordAsync(string email, string oldPassword, string newPassword);
        Task<AuthResult> ChangeEmailAsync(string email, string password, string newEmail);
    }
}
