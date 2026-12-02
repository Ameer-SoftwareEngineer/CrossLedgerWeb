using MediatR;

namespace CrossLedgerWeb.Application.Auth;

public sealed record SendLoginSmsCodeCommand(string ChallengeToken, string? BotVerificationToken = null) : IRequest;
