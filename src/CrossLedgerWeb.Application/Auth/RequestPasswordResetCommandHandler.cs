using CrossLedgerWeb.Application.Abstractions;
using CrossLedgerWeb.Application.Exceptions;
using MediatR;

namespace CrossLedgerWeb.Application.Auth;

public sealed class RequestPasswordResetCommandHandler : IRequestHandler<RequestPasswordResetCommand>
{
    private readonly IIdentityService _identity;
    private readonly IBotVerificationService _botVerification;

    public RequestPasswordResetCommandHandler(IIdentityService identity, IBotVerificationService botVerification)
    {
        _identity = identity;
        _botVerification = botVerification;
    }

    public async Task Handle(RequestPasswordResetCommand request, CancellationToken cancellationToken)
    {
        if (!await _botVerification.VerifyAsync(request.BotVerificationToken, cancellationToken))
            throw new BotVerificationFailedException();

        await _identity.RequestPasswordResetAsync(request.Email, cancellationToken);
    }
}
