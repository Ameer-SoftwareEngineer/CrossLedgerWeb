using CrossLedgerWeb.Application.Auth;
using CrossLedgerWeb.Domain.ValueObjects;

namespace CrossLedgerWeb.Application.Abstractions;

/// <summary>
/// The boundary around ASP.NET Core Identity: Application depends on this, never on
/// UserManager/SignInManager directly, so the password hashing scheme, lockout policy
/// and user store stay Infrastructure's concern (specification 6.1).
/// </summary>
public interface IIdentityService
{
    Task<RegistrationOutcome> RegisterAsync(RegistrationDetails details, CancellationToken cancellationToken);

    Task<CredentialValidationOutcome> ValidateCredentialsAsync(string email, string password, CancellationToken cancellationToken);

    Task<UserProfile?> GetProfileAsync(UserId userId, CancellationToken cancellationToken);

    /// <summary>The KYC profile a user can view about themselves (the Profile page) -
    /// unlike GetProfileAsync, which is the auth pipeline's own minimal Email+Roles
    /// shape.</summary>
    Task<MyProfile?> GetMyProfileAsync(UserId userId, CancellationToken cancellationToken);

    /// <summary>Resolves a transfer recipient by email - null if there's no account with
    /// that email, it isn't Approved, or it doesn't hold the Customer role. Never reveals
    /// which of those is the actual reason (no account-enumeration oracle), and only ever
    /// returns the minimal <see cref="RecipientProfile"/> shape, not the full profile.</summary>
    Task<RecipientProfile?> FindTransferRecipientAsync(string email, CancellationToken cancellationToken);

    /// <summary>Silently no-ops if the email doesn't match an account - the caller
    /// always reports success either way, so a wrong email can never be distinguished
    /// from a right one (no account-enumeration oracle).</summary>
    Task RequestPasswordResetAsync(string email, CancellationToken cancellationToken);

    /// <summary>False if the email doesn't match an account or the token is invalid/expired.</summary>
    Task<bool> ResetPasswordAsync(string email, string token, string newPassword, CancellationToken cancellationToken);

    /// <summary>Whether the user's phone number has completed SMS two-factor
    /// verification at least once (specification 9's login 2FA) - backed by Identity's
    /// own PhoneNumberConfirmed, so no separate "SMS credential" table is needed.</summary>
    Task<TwoFactorPhoneStatus> GetTwoFactorPhoneStatusAsync(UserId userId, CancellationToken cancellationToken);

    /// <summary>Generates a fresh code via Identity's built-in phone token provider and
    /// hands it to ISmsSender - a new code every call, never reused across logins.</summary>
    Task SendTwoFactorSmsCodeAsync(UserId userId, CancellationToken cancellationToken);

    /// <summary>Verifies a code from SendTwoFactorSmsCodeAsync. On the first successful
    /// verification ever for this user, also marks the phone as confirmed - completing
    /// SMS 2FA enrolment and this verification in the same step.</summary>
    Task<bool> VerifyTwoFactorSmsCodeAsync(UserId userId, string code, CancellationToken cancellationToken);
}

public sealed record TwoFactorPhoneStatus(bool IsVerified, string? MaskedPhoneNumber);
