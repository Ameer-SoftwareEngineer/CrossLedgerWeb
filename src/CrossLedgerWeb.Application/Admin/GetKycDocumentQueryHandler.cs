using CrossLedgerWeb.Application.Abstractions;
using CrossLedgerWeb.Domain.Security;
using CrossLedgerWeb.Domain.ValueObjects;
using MediatR;

namespace CrossLedgerWeb.Application.Admin;

public sealed class GetKycDocumentQueryHandler : IRequestHandler<GetKycDocumentQuery, KycDocument?>
{
    private readonly IUserAdminService _userAdmin;
    private readonly ISecurityAuditLogRepository _auditLog;
    private readonly IRequestContextAccessor _requestContext;
    private readonly IClock _clock;

    public GetKycDocumentQueryHandler(
        IUserAdminService userAdmin, ISecurityAuditLogRepository auditLog, IRequestContextAccessor requestContext, IClock clock)
    {
        _userAdmin = userAdmin;
        _auditLog = auditLog;
        _requestContext = requestContext;
        _clock = clock;
    }

    public async Task<KycDocument?> Handle(GetKycDocumentQuery request, CancellationToken cancellationToken)
    {
        var document = await _userAdmin.GetKycDocumentAsync(request.UserId, cancellationToken);

        // Only log an actual view - a miss (no document on file) exposed nothing sensitive.
        if (document is not null)
        {
            await _auditLog.RecordAsync(
                new SecurityAuditEvent(
                    SecurityAuditEventId.New(), request.AdminUserId, $"Viewed KYC document for user {request.UserId}",
                    SecurityEventType.KycDocumentViewed, succeeded: true, failureReason: null,
                    _requestContext.IpAddress, _requestContext.UserAgent, _clock.UtcNow),
                cancellationToken);
        }

        return document;
    }
}
