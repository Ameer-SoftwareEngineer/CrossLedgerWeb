using CrossLedgerWeb.Application.Abstractions;
using CrossLedgerWeb.Application.Exceptions;
using CrossLedgerWeb.Domain.Auth;
using CrossLedgerWeb.Domain.Security;
using CrossLedgerWeb.Domain.ValueObjects;
using MediatR;

namespace CrossLedgerWeb.Application.Auth;

public sealed class CompleteWebAuthnRegistrationCommandHandler : IRequestHandler<CompleteWebAuthnRegistrationCommand, WebAuthnCredentialSummary>
{
    private readonly IWebAuthnCeremonyTokenValidator _ceremonyValidator;
    private readonly IWebAuthnService _webAuthn;
    private readonly IWebAuthnCredentialRepository _credentials;
    private readonly ISecurityAuditLogRepository _auditLog;
    private readonly IRequestContextAccessor _requestContext;
    private readonly IClock _clock;

    public CompleteWebAuthnRegistrationCommandHandler(
        IWebAuthnCeremonyTokenValidator ceremonyValidator,
        IWebAuthnService webAuthn,
        IWebAuthnCredentialRepository credentials,
        ISecurityAuditLogRepository auditLog,
        IRequestContextAccessor requestContext,
        IClock clock)
    {
        _ceremonyValidator = ceremonyValidator;
        _webAuthn = webAuthn;
        _credentials = credentials;
        _auditLog = auditLog;
        _requestContext = requestContext;
        _clock = clock;
    }

    public async Task<WebAuthnCredentialSummary> Handle(CompleteWebAuthnRegistrationCommand request, CancellationToken cancellationToken)
    {
        var ceremony = _ceremonyValidator.Validate(request.CeremonyToken);
        if (!ceremony.IsValid || ceremony.UserId != request.UserId)
            throw new InvalidWebAuthnCeremonyException();

        var outcome = await _webAuthn.CompleteRegistrationAsync(
            request.AttestationResponseJson,
            ceremony.OptionsJson!,
            (credentialId, ct) => IsCredentialIdUniqueAsync(credentialId, ct),
            cancellationToken);

        if (!outcome.Success)
            throw new WebAuthnRegistrationFailedException(outcome.ErrorMessage ?? "unknown error");

        var now = _clock.UtcNow;
        var credential = new WebAuthnCredential(
            WebAuthnCredentialId.New(), request.UserId, outcome.CredentialId!, outcome.PublicKey!,
            outcome.SignatureCounter, outcome.AaGuid, outcome.CredentialType!, request.Nickname, now);
        _credentials.Add(credential);

        await _auditLog.RecordAsync(
            new SecurityAuditEvent(
                SecurityAuditEventId.New(), request.UserId, request.Nickname, SecurityEventType.WebAuthnCredentialRegistered,
                succeeded: true, failureReason: null, _requestContext.IpAddress, _requestContext.UserAgent, now),
            cancellationToken);

        return new WebAuthnCredentialSummary(credential.Id, credential.Nickname, credential.CreatedAt, credential.LastUsedAt);
    }

    private async Task<bool> IsCredentialIdUniqueAsync(byte[] credentialId, CancellationToken cancellationToken) =>
        !await _credentials.ExistsByCredentialIdAsync(credentialId, cancellationToken);
}
