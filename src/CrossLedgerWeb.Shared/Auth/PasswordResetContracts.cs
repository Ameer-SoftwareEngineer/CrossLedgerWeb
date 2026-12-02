namespace CrossLedgerWeb.Shared.Auth;

public sealed record ForgotPasswordRequest(string Email, string? BotVerificationToken = null);

public sealed record ResetPasswordRequest(string Email, string Token, string NewPassword);
