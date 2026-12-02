namespace CrossLedgerWeb.Application.Exceptions;

/// <summary>Thrown when IBotVerificationService.VerifyAsync returns false - carries no
/// further detail, same spirit as InvalidCredentialsException not distinguishing its
/// causes.</summary>
public sealed class BotVerificationFailedException : Exception
{
    public BotVerificationFailedException() : base("Bot verification failed.")
    {
    }
}
