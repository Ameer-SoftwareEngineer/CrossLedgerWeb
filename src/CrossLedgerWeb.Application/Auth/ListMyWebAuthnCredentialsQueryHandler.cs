using CrossLedgerWeb.Application.Abstractions;
using MediatR;

namespace CrossLedgerWeb.Application.Auth;

public sealed class ListMyWebAuthnCredentialsQueryHandler : IRequestHandler<ListMyWebAuthnCredentialsQuery, IReadOnlyList<WebAuthnCredentialSummary>>
{
    private readonly IWebAuthnCredentialRepository _credentials;

    public ListMyWebAuthnCredentialsQueryHandler(IWebAuthnCredentialRepository credentials)
    {
        _credentials = credentials;
    }

    public async Task<IReadOnlyList<WebAuthnCredentialSummary>> Handle(ListMyWebAuthnCredentialsQuery request, CancellationToken cancellationToken)
    {
        var credentials = await _credentials.GetByUserIdAsync(request.UserId, cancellationToken);

        return credentials
            .OrderByDescending(c => c.LastUsedAt ?? c.CreatedAt)
            .Select(c => new WebAuthnCredentialSummary(c.Id, c.Nickname, c.CreatedAt, c.LastUsedAt))
            .ToList();
    }
}
