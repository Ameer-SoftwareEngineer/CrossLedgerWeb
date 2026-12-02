using CrossLedgerWeb.Application.Abstractions;
using CrossLedgerWeb.Application.Exceptions;
using MediatR;

namespace CrossLedgerWeb.Application.Auth;

public sealed class SendLoginSmsCodeCommandHandler : IRequestHandler<SendLoginSmsCodeCommand>
{
    private readonly ITwoFactorChallengeTokenValidator _challengeValidator;
    private readonly IIdentityService _identity;
    private readonly IBotVerificationService _botVerification;

    public SendLoginSmsCodeCommandHandler(
        ITwoFactorChallengeTokenValidator challengeValidator, IIdentityService identity, IBotVerificationService botVerification)
    {
        _challengeValidator = challengeValidator;
        _identity = identity;
        _botVerification = botVerification;
    }

    public async Task Handle(SendLoginSmsCodeCommand request, CancellationToken cancellationToken)
    {
        if (!await _botVerification.VerifyAsync(request.BotVerificationToken, cancellationToken))
            throw new BotVerificationFailedException();

        var validation = _challengeValidator.Validate(request.ChallengeToken);
        if (!validation.IsValid)
            throw new InvalidTwoFactorChallengeException();

        await _identity.SendTwoFactorSmsCodeAsync(validation.UserId!.Value, cancellationToken);
    }
}
