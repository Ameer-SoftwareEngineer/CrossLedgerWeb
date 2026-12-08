using CrossLedgerWeb.Application.Abstractions;
using CrossLedgerWeb.Application.Exceptions;
using CrossLedgerWeb.Domain.Security;
using CrossLedgerWeb.Domain.ValueObjects;
using MediatR;

namespace CrossLedgerWeb.Application.Auth;

/// <summary>Non-admin callers may freely remove their last credential - WebAuthn is
/// only an optional extra factor for them. An Admin-role caller's last remaining
/// credential is their only accepted login method, so removing it would lock them out
/// with no fallback (RecoveryCode isn't accepted for Admin accounts) - blocked via
/// LastWebAuthnCredentialException.</summary>
public sealed class RemoveWebAuthnCredentialCommandHandler : IRequestHandler<RemoveWebAuthnCredentialCommand>
{
    private readonly IWebAuthnCredentialRepository _credentials;
    private readonly IIdentityService _identity;
    private readonly ISecurityAuditLogRepository _auditLog;
    private readonly IRequestContextAccessor _requestContext;
    private readonly IClock _clock;

    public RemoveWebAuthnCredentialCommandHandler(
        IWebAuthnCredentialRepository credentials,
        IIdentityService identity,
        ISecurityAuditLogRepository auditLog,
        IRequestContextAccessor requestContext,
        IClock clock)
    {
        _credentials = credentials;
        _identity = identity;
        _auditLog = auditLog;
        _requestContext = requestContext;
        _clock = clock;
    }

    public async Task Handle(RemoveWebAuthnCredentialCommand request, CancellationToken cancellationToken)
    {
        var credential = await _credentials.GetByIdAsync(request.CredentialId, cancellationToken);
        if (credential is null || credential.UserId != request.UserId)
            throw new WebAuthnCredentialNotFoundException(request.CredentialId);

        var profile = await _identity.GetProfileAsync(request.UserId, cancellationToken)
            ?? throw new InvalidCredentialsException();

        if (profile.Roles.Contains(Roles.Admin))
        {
            var remaining = await _credentials.GetByUserIdAsync(request.UserId, cancellationToken);
            if (remaining.Count <= 1)
                throw new LastWebAuthnCredentialException();
        }

        _credentials.Remove(credential);

        var now = _clock.UtcNow;
        await _auditLog.RecordAsync(
            new SecurityAuditEvent(
                SecurityAuditEventId.New(), request.UserId, credential.Nickname, SecurityEventType.WebAuthnCredentialRemoved,
                succeeded: true, failureReason: null, _requestContext.IpAddress, _requestContext.UserAgent, now),
            cancellationToken);
    }
}
