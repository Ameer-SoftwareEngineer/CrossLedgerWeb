namespace CrossLedgerWeb.Application.Abstractions;

/// <summary>Defense-in-depth gate against scripted/automated abuse on the public auth
/// endpoints (registration, login, password-reset request, login SMS send) - orthogonal to
/// account enumeration and rate limiting, not a replacement for either. Verifies a
/// client-supplied token against whichever CAPTCHA-style provider BotVerificationOptions
/// points at. See DevNoOpBotVerificationService's own doc comment for why every dev/test/CI
/// run never actually calls a real provider today.</summary>
public interface IBotVerificationService
{
    Task<bool> VerifyAsync(string? token, CancellationToken cancellationToken);
}
