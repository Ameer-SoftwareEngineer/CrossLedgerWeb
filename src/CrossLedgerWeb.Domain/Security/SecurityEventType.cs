namespace CrossLedgerWeb.Domain.Security;

public enum SecurityEventType
{
    LoginPassword,
    TwoFactorChallenge,
    StepUpToken,
    TwoFactorDisabled,
    TrustedDeviceGranted,
    TrustedDeviceRevoked,
    WebAuthnCredentialRegistered,
    WebAuthnCredentialRemoved,

    // Admin actions below - unlike every event above (where the acting user and the
    // subject of the event are the same person), UserId here is the ACTING ADMIN, not
    // a target. Added so the Admin Console's own "Security Events" tab can finally
    // answer "who approved this" / "who changed this role" - previously nothing an
    // admin did was recorded anywhere queryable.
    RoleChanged,
    RegistrationApproved,
    RegistrationRejected,
    CardRequestApproved,
    CardRequestRejected,
    ManualTransferPosted,
    ManualReviewResolved,
    CardMarkedShipped,
    CardMarkedDelivered,
    CardMarkedReturned,
    CardMarkedFailed,

    // Fraud-monitoring agent events below. NewDeviceLoginDetected is written inline by
    // VerifyTwoFactorLoginCommandHandler (UserId is the logging-in user, same convention
    // as the auth events above it); the rest are written by
    // RunFraudDetectionCycleCommandHandler (UserId, where present, is whichever user the
    // underlying FraudFlag identifies - never an "acting admin" the way the admin events
    // above are).
    NewDeviceLoginDetected,
    ImpossibleTravelFlagged,
    VelocitySpikeFlagged,
    CredentialStuffingFlagged,
    AdminActionAnomalyFlagged,
    WalletAutoFrozen,
    FraudFlagResolved,

    /// <summary>An admin manually reversed a payout stuck in PendingManual (specification
    /// 5.5) - the one admin action in this enum that actually moves money, not just an
    /// acknowledgment like ManualReviewResolved.</summary>
    PayoutManuallyReversed,

    /// <summary>An admin opened a customer's KYC proof-of-address/ID document
    /// (GetKycDocumentQueryHandler) - arguably the most sensitive read in the whole
    /// console, and previously the one admin action with no audit trail at all.</summary>
    KycDocumentViewed,

    /// <summary>An admin manually cleared a user's ASP.NET Identity lockout
    /// (UnlockUserCommandHandler) - previously the Users tab could only ever show a
    /// "Locked" chip, with no admin action to do anything about it.</summary>
    UserUnlocked,
}
