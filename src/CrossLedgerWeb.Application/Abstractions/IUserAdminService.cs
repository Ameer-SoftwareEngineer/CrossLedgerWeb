using CrossLedgerWeb.Application.Admin;
using CrossLedgerWeb.Domain.ValueObjects;

namespace CrossLedgerWeb.Application.Abstractions;

/// <summary>The boundary around ASP.NET Core Identity's UserManager/RoleManager for
/// admin-facing user management (specification 9's Admin Console, the RBAC proof) -
/// mirrors IIdentityService's own reason for existing: Application depends on this, never
/// on UserManager directly.</summary>
public interface IUserAdminService
{
    Task<IReadOnlyList<UserSummary>> ListUsersAsync(CancellationToken cancellationToken);

    /// <summary>Replaces the user's role set with exactly the roles given. Returns false
    /// if no user with this id exists.</summary>
    Task<bool> SetRolesAsync(UserId userId, IReadOnlyList<string> roles, CancellationToken cancellationToken);

    Task<IReadOnlyList<PendingRegistration>> ListPendingRegistrationsAsync(CancellationToken cancellationToken);

    /// <summary>Returns false if no user with this id exists.</summary>
    Task<bool> ApproveRegistrationAsync(UserId userId, CancellationToken cancellationToken);

    /// <summary>Returns false if no user with this id exists.</summary>
    Task<bool> RejectRegistrationAsync(UserId userId, CancellationToken cancellationToken);

    Task<KycDocument?> GetKycDocumentAsync(UserId userId, CancellationToken cancellationToken);

    /// <summary>Every Admin-role user's email - the "who to notify" list for the fraud
    /// agent's High-severity alert email (RunFraudDetectionCycleCommandHandler). No caller
    /// needs anything more than the email, so this returns that directly rather than full
    /// UserSummary rows.</summary>
    Task<IReadOnlyList<string>> GetAdminEmailsAsync(CancellationToken cancellationToken);

    /// <summary>Clears ASP.NET Identity's lockout end date and resets the failed-access
    /// counter - previously the Users tab could only ever show a "Locked" chip, with no
    /// admin action to do anything about it (the lockout otherwise only clears itself
    /// after 15 minutes). Returns false if no user with this id exists.</summary>
    Task<bool> UnlockUserAsync(UserId userId, CancellationToken cancellationToken);
}
