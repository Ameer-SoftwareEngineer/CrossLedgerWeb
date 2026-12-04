using CrossLedgerWeb.Application.Abstractions;
using CrossLedgerWeb.Application.Exceptions;
using CrossLedgerWeb.Domain.Auth;
using CrossLedgerWeb.Domain.Security;
using CrossLedgerWeb.Domain.ValueObjects;
using MediatR;

namespace CrossLedgerWeb.Application.Auth;

/// <summary>The second step of every login once a method is already enrolled - mirrors
/// RequestStepUpTokenCommandHandler's TOTP replay-then-verify ordering for the Totp
/// branch, and delegates to IIdentityService for the Sms branch, which also marks the
/// phone confirmed on its first-ever successful verification.</summary>
public sealed class VerifyTwoFactorLoginCommandHandler : IRequestHandler<VerifyTwoFactorLoginCommand, LoginResult>
{
    private static readonly TimeSpan UsedCodeRetention = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan TrustedDeviceValidity = TimeSpan.FromDays(30);

    /// <summary>Mirrors Identity's own password-lockout shape (DependencyInjection.cs's
    /// MaxFailedAccessAttempts = 5) for the 2FA step, which previously had no
    /// account-level signal of its own - only the generic per-user/per-IP API rate
    /// limit. Counts failures across every method (Totp/Sms/RecoveryCode all record the
    /// same SecurityEventType.TwoFactorChallenge failure), since they're all guesses
    /// against the same account.</summary>
    private const int LockoutThreshold = 5;
    private static readonly TimeSpan LockoutWindow = TimeSpan.FromMinutes(15);

    private readonly ITwoFactorChallengeTokenValidator _challengeValidator;
    private readonly IIdentityService _identity;
    private readonly ITwoFactorCredentialRepository _credentials;
    private readonly IUsedTotpCodeRepository _usedCodes;
    private readonly IRecoveryCodeRepository _recoveryCodes;
    private readonly ITotpProvider _totp;
    private readonly ILoginTokenIssuer _tokenIssuer;
    private readonly ITrustedDeviceRepository _trustedDevices;
    private readonly ISecurityAuditLogRepository _auditLog;
    private readonly IRequestContextAccessor _requestContext;
    private readonly IClock _clock;

    public VerifyTwoFactorLoginCommandHandler(
        ITwoFactorChallengeTokenValidator challengeValidator,
        IIdentityService identity,
        ITwoFactorCredentialRepository credentials,
        IUsedTotpCodeRepository usedCodes,
        IRecoveryCodeRepository recoveryCodes,
        ITotpProvider totp,
        ILoginTokenIssuer tokenIssuer,
        ITrustedDeviceRepository trustedDevices,
        ISecurityAuditLogRepository auditLog,
        IRequestContextAccessor requestContext,
        IClock clock)
    {
        _challengeValidator = challengeValidator;
        _identity = identity;
        _credentials = credentials;
        _usedCodes = usedCodes;
        _recoveryCodes = recoveryCodes;
        _totp = totp;
        _tokenIssuer = tokenIssuer;
        _trustedDevices = trustedDevices;
        _auditLog = auditLog;
        _requestContext = requestContext;
        _clock = clock;
    }

    public async Task<LoginResult> Handle(VerifyTwoFactorLoginCommand request, CancellationToken cancellationToken)
    {
        var validation = _challengeValidator.Validate(request.ChallengeToken);
        if (!validation.IsValid)
            throw new InvalidTwoFactorChallengeException();

        var userId = validation.UserId!.Value;
        var now = _clock.UtcNow;

        // Checked before evaluating the submitted code at all - a correct code
        // presented after the threshold is already hit is still rejected, same as a
        // correct password is still rejected once Identity's own lockout has tripped.
        var recentFailures = await _auditLog.CountFailuresSinceAsync(
            userId, SecurityEventType.TwoFactorChallenge, now - LockoutWindow, cancellationToken);
        if (recentFailures >= LockoutThreshold)
            throw new TwoFactorLockedOutException();

        if (request.Method == TwoFactorMethods.Totp)
        {
            var credential = await _credentials.GetByUserIdAsync(userId, cancellationToken);
            if (credential is null || !credential.IsEnabled)
                throw new TwoFactorNotEnabledException();

            if (await _usedCodes.IsActiveAsync(userId, request.Code, now, cancellationToken))
            {
                await RecordAsync(userId, succeeded: false, "CodeReplayed", cancellationToken);
                throw new InvalidTwoFactorCodeException();
            }

            if (!_totp.VerifyCode(credential.Secret, request.Code))
            {
                await RecordAsync(userId, succeeded: false, "InvalidCode", cancellationToken);
                throw new InvalidTwoFactorCodeException();
            }

            _usedCodes.Add(new UsedTotpCode(UsedTotpCodeId.New(), userId, request.Code, now, now + UsedCodeRetention));
        }
        else if (request.Method == TwoFactorMethods.Sms)
        {
            var verified = await _identity.VerifyTwoFactorSmsCodeAsync(userId, request.Code, cancellationToken);
            if (!verified)
            {
                await RecordAsync(userId, succeeded: false, "InvalidCode", cancellationToken);
                throw new InvalidTwoFactorCodeException();
            }
        }
        else if (request.Method == TwoFactorMethods.RecoveryCode)
        {
            var codes = await _recoveryCodes.GetByUserIdAsync(userId, cancellationToken);
            var hash = RecoveryCodeGenerator.Hash(request.Code);
            var match = codes.FirstOrDefault(c => !c.IsUsed && c.CodeHash == hash);
            if (match is null)
            {
                await RecordAsync(userId, succeeded: false, "InvalidCode", cancellationToken);
                throw new InvalidTwoFactorCodeException();
            }

            match.Consume(now);
        }
        else if (request.Method == TwoFactorMethods.TrustedDevice)
        {
            var device = await _trustedDevices.GetByTokenHashAsync(RefreshTokenGenerator.Hash(request.Code), cancellationToken);
            if (device is null || device.UserId != userId || !device.IsActive(now))
            {
                await RecordAsync(userId, succeeded: false, "InvalidOrExpiredTrustedDevice", cancellationToken);
                throw new InvalidTwoFactorCodeException();
            }

            device.MarkUsed(now);
        }
        else
        {
            throw new InvalidTwoFactorCodeException();
        }

        // Read BEFORE this login's own success row is written below, so it only ever
        // sees prior logins - no off-by-one filtering needed to exclude the current one.
        var priorLogins = await _auditLog.ListRecentForUserAsync(
            userId, SecurityEventType.TwoFactorChallenge, succeededOnly: true, limit: 20, cancellationToken);

        // FailureReason is overloaded as a general free-text tag here, not just for
        // failures - a recovery-code login is rarer and more sensitive than a normal
        // Totp/Sms pass, so it's worth being able to pick out in the Admin Console's
        // security timeline at a glance rather than looking identical to any other
        // successful TwoFactorChallenge row.
        var successTag = request.Method == TwoFactorMethods.RecoveryCode ? "RecoveryCodeUsed" : null;
        await RecordAsync(userId, succeeded: true, successTag, cancellationToken);

        // Cheap, no external calls - a signal for the async fraud agent to act on, not a
        // blocking check. A brand-new device already had to clear full TOTP/SMS 2FA to
        // get here (it can't have a trusted-device token yet), so this never re-gates an
        // already-enforced login; it just leaves a distinctly-tagged, queryable event.
        var seenBefore = priorLogins.Any(e => e.IpAddress == _requestContext.IpAddress && e.UserAgent == _requestContext.UserAgent);
        if (!seenBefore)
        {
            await _auditLog.RecordAsync(
                new SecurityAuditEvent(
                    SecurityAuditEventId.New(), userId, userId.ToString(), SecurityEventType.NewDeviceLoginDetected, succeeded: true,
                    failureReason: null, _requestContext.IpAddress, _requestContext.UserAgent, now),
                cancellationToken);
        }

        var profile = await _identity.GetProfileAsync(userId, cancellationToken)
            ?? throw new InvalidCredentialsException();

        var result = _tokenIssuer.IssueTokens(userId, profile.Email, profile.Roles);

        // Only offered after an explicit Totp/Sms verification, never re-granted from an
        // already-trusted device - a 30-day grant is a fixed window from when the user
        // opted in, not a sliding one that silently renews itself forever.
        if (request.RememberDevice && request.Method != TwoFactorMethods.TrustedDevice && request.Method != TwoFactorMethods.RecoveryCode)
        {
            var rawToken = RefreshTokenGenerator.GenerateRawToken();
            var deviceLabel = TrustedDeviceLabeler.Describe(_requestContext.UserAgent);
            var device = new TrustedDevice(
                TrustedDeviceId.New(), userId, RefreshTokenGenerator.Hash(rawToken), deviceLabel, now, TrustedDeviceValidity);
            _trustedDevices.Add(device);
            result = result with { TrustedDeviceToken = rawToken };

            await _auditLog.RecordAsync(
                new SecurityAuditEvent(
                    SecurityAuditEventId.New(), userId, deviceLabel, SecurityEventType.TrustedDeviceGranted, succeeded: true,
                    failureReason: null, _requestContext.IpAddress, _requestContext.UserAgent, now),
                cancellationToken);
        }

        return result;
    }

    private Task RecordAsync(UserId userId, bool succeeded, string? failureReason, CancellationToken cancellationToken) =>
        _auditLog.RecordAsync(
            new SecurityAuditEvent(
                SecurityAuditEventId.New(), userId, userId.ToString(), SecurityEventType.TwoFactorChallenge, succeeded, failureReason,
                _requestContext.IpAddress, _requestContext.UserAgent, _clock.UtcNow),
            cancellationToken);
}
