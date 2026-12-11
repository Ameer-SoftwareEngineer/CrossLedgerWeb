using CrossLedgerWeb.Application.Exceptions;
using CrossLedgerWeb.Domain.Exceptions;
using CrossLedgerWeb.Infrastructure;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace CrossLedgerWeb.Api.ExceptionHandling;

/// <summary>
/// Maps domain and application exceptions to the HTTP status codes the specification
/// calls for - e.g. QuoteExpiredException -> 409 QUOTE_EXPIRED (2.2), InsufficientFunds
/// -> a clean 409 rather than a raw 500 (2.4) - so a handler never needs its own
/// try/catch just to shape a response.
/// </summary>
public sealed class DomainExceptionHandler : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        if (exception is ValidationException validationException)
        {
            var errors = new Dictionary<string, string[]>(validationException.Errors);
            var validationProblem = new ValidationProblemDetails(errors)
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "One or more validation errors occurred.",
            };

            httpContext.Response.StatusCode = StatusCodes.Status400BadRequest;
            await httpContext.Response.WriteAsJsonAsync(validationProblem, cancellationToken);
            return true;
        }

        var (statusCode, title, code) = exception switch
        {
            WalletNotFoundException => (StatusCodes.Status404NotFound, "Wallet not found", "WALLET_NOT_FOUND"),
            RecipientNotFoundException => (StatusCodes.Status404NotFound, "Recipient not found", "RECIPIENT_NOT_FOUND"),
            TransferNotFoundException => (StatusCodes.Status404NotFound, "Transfer not found", "TRANSFER_NOT_FOUND"),
            UserNotFoundException => (StatusCodes.Status404NotFound, "User not found", "USER_NOT_FOUND"),
            QuoteNotFoundException => (StatusCodes.Status404NotFound, "Quote not found", "QUOTE_NOT_FOUND"),
            QuoteExpiredException => (StatusCodes.Status409Conflict, "Quote expired", "QUOTE_EXPIRED"),
            QuoteAlreadyUsedException => (StatusCodes.Status409Conflict, "Quote already used", "QUOTE_ALREADY_USED"),
            OtcRequestNotFoundException => (StatusCodes.Status404NotFound, "OTC request not found", "OTC_REQUEST_NOT_FOUND"),
            InvalidOtcRequestStateException => (StatusCodes.Status409Conflict, "OTC request already resolved", "OTC_REQUEST_ALREADY_RESOLVED"),
            CardNotFoundException => (StatusCodes.Status404NotFound, "Card not found", "CARD_NOT_FOUND"),
            CardAuthorizationNotFoundException => (StatusCodes.Status404NotFound, "Card authorization not found", "CARD_AUTHORIZATION_NOT_FOUND"),
            TrustedDeviceNotFoundException => (StatusCodes.Status404NotFound, "Trusted device not found", "TRUSTED_DEVICE_NOT_FOUND"),
            InvalidCardStateException => (StatusCodes.Status409Conflict, "Card does not allow this action", "INVALID_CARD_STATE"),
            InvalidCardAuthorizationHoldStateException => (StatusCodes.Status409Conflict, "Card authorization hold does not allow this action", "INVALID_CARD_AUTHORIZATION_HOLD_STATE"),
            InvalidCardFulfillmentStateException => (StatusCodes.Status409Conflict, "Card fulfillment does not allow this action", "INVALID_CARD_FULFILLMENT_STATE"),
            CardNotActivatedException => (StatusCodes.Status409Conflict, "Card has not been activated", "CARD_NOT_ACTIVATED"),
            CardSpendingLimitExceededException => (StatusCodes.Status409Conflict, "Card spending limit exceeded", "CARD_SPENDING_LIMIT_EXCEEDED"),
            CardMerchantCategoryBlockedException => (StatusCodes.Status409Conflict, "Merchant category blocked", "CARD_CATEGORY_BLOCKED"),
            CardCountryNotAllowedException => (StatusCodes.Status409Conflict, "Merchant country not allowed", "CARD_COUNTRY_NOT_ALLOWED"),
            CardDailySpendingLimitExceededException => (StatusCodes.Status409Conflict, "Card daily spending limit exceeded", "CARD_DAILY_LIMIT_EXCEEDED"),
            CardMonthlySpendingLimitExceededException => (StatusCodes.Status409Conflict, "Card monthly spending limit exceeded", "CARD_MONTHLY_LIMIT_EXCEEDED"),
            MerchantSettlementWalletNotConfiguredException => (StatusCodes.Status500InternalServerError, "Merchant settlement wallet not configured", "MERCHANT_SETTLEMENT_WALLET_MISSING"),
            InsufficientFundsException => (StatusCodes.Status409Conflict, "Insufficient funds", "INSUFFICIENT_FUNDS"),
            WalletFrozenException => (StatusCodes.Status409Conflict, "Wallet is frozen", "WALLET_FROZEN"),
            InvalidWalletStateException => (StatusCodes.Status409Conflict, "Wallet does not allow this action", "INVALID_WALLET_STATE"),
            FraudFlagNotFoundException => (StatusCodes.Status404NotFound, "Fraud flag not found", "FRAUD_FLAG_NOT_FOUND"),
            InvalidFraudFlagStateException => (StatusCodes.Status409Conflict, "Fraud flag does not allow this action", "INVALID_FRAUD_FLAG_STATE"),
            CurrencyMismatchException => (StatusCodes.Status400BadRequest, "Currency mismatch", "CURRENCY_MISMATCH"),
            TransferLimitExceededException => (StatusCodes.Status409Conflict, "Rolling transfer limit exceeded", "TRANSFER_LIMIT_EXCEEDED"),
            ExchangeRateUnavailableException => (StatusCodes.Status503ServiceUnavailable, "Exchange rate unavailable", "RATE_UNAVAILABLE"),
            SettlementWalletNotConfiguredException => (StatusCodes.Status500InternalServerError, "Settlement wallet not configured", "SETTLEMENT_WALLET_MISSING"),
            RegistrationFailedException => (StatusCodes.Status400BadRequest, "Registration failed", "REGISTRATION_FAILED"),
            BotVerificationFailedException => (StatusCodes.Status403Forbidden, "Bot verification failed", "BOT_VERIFICATION_FAILED"),
            InvalidCredentialsException => (StatusCodes.Status401Unauthorized, "Invalid credentials", "INVALID_CREDENTIALS"),
            AccountPendingApprovalException => (StatusCodes.Status403Forbidden, "Account pending approval", "ACCOUNT_PENDING_APPROVAL"),
            AccountRegistrationRejectedException => (StatusCodes.Status403Forbidden, "Registration rejected", "ACCOUNT_REGISTRATION_REJECTED"),
            InvalidRefreshTokenException => (StatusCodes.Status401Unauthorized, "Invalid refresh token", "INVALID_REFRESH_TOKEN"),
            RefreshTokenReuseDetectedException => (StatusCodes.Status401Unauthorized, "Refresh token reuse detected", "REFRESH_TOKEN_REUSE_DETECTED"),
            TwoFactorNotEnabledException => (StatusCodes.Status409Conflict, "Two-factor authentication not enabled", "TWO_FACTOR_NOT_ENABLED"),
            InvalidTotpCodeException => (StatusCodes.Status401Unauthorized, "Invalid authenticator code", "INVALID_TOTP_CODE"),
            TotpCodeReplayedException => (StatusCodes.Status401Unauthorized, "Authenticator code already used", "TOTP_CODE_REPLAYED"),
            InvalidTwoFactorChallengeException => (StatusCodes.Status401Unauthorized, "Invalid verification session", "INVALID_TWO_FACTOR_CHALLENGE"),
            InvalidTwoFactorCodeException => (StatusCodes.Status401Unauthorized, "Invalid verification code", "INVALID_TWO_FACTOR_CODE"),
            TwoFactorLockedOutException => (StatusCodes.Status403Forbidden, "Too many failed verification attempts", "TWO_FACTOR_LOCKED_OUT"),
            TwoFactorMethodNotAllowedException => (StatusCodes.Status403Forbidden, "This verification method is not allowed for this account", "TWO_FACTOR_METHOD_NOT_ALLOWED"),
            WebAuthnCredentialNotFoundException => (StatusCodes.Status404NotFound, "Security key not found", "WEBAUTHN_CREDENTIAL_NOT_FOUND"),
            LastWebAuthnCredentialException => (StatusCodes.Status409Conflict, "Cannot remove your last security key", "LAST_WEBAUTHN_CREDENTIAL"),
            WebAuthnRegistrationFailedException => (StatusCodes.Status400BadRequest, "Security key registration failed", "WEBAUTHN_REGISTRATION_FAILED"),
            InvalidWebAuthnCeremonyException => (StatusCodes.Status401Unauthorized, "Invalid verification session", "INVALID_WEBAUTHN_CEREMONY"),
            InvalidPasswordResetException => (StatusCodes.Status400BadRequest, "Invalid password reset", "INVALID_PASSWORD_RESET"),
            RecoveryCodeAlreadyUsedException => (StatusCodes.Status409Conflict, "Recovery code already used", "RECOVERY_CODE_ALREADY_USED"),
            PayoutNotFoundException => (StatusCodes.Status404NotFound, "Payout not found", "PAYOUT_NOT_FOUND"),
            NoRouteAvailableException => (StatusCodes.Status503ServiceUnavailable, "No provider can serve this corridor", "NO_ROUTE_AVAILABLE"),
            PayoutReserveWalletNotConfiguredException => (StatusCodes.Status500InternalServerError, "Payout reserve wallet not configured", "PAYOUT_RESERVE_WALLET_MISSING"),
            InvalidPayoutTransitionException => (StatusCodes.Status409Conflict, "Invalid payout state transition", "INVALID_PAYOUT_TRANSITION"),
            ConcurrencyConflictException => (StatusCodes.Status409Conflict, "Concurrent update conflict", "CONCURRENCY_CONFLICT"),
            ArgumentException => (StatusCodes.Status400BadRequest, "Invalid request", "INVALID_ARGUMENT"),
            _ => (StatusCodes.Status500InternalServerError, "An unexpected error occurred", "UNEXPECTED_ERROR"),
        };

        var problemDetails = new ProblemDetails
        {
            Status = statusCode,
            Title = title,
            Detail = exception.Message,
            Extensions = { ["code"] = code },
        };

        httpContext.Response.StatusCode = statusCode;
        await httpContext.Response.WriteAsJsonAsync(problemDetails, cancellationToken);
        return true;
    }
}
