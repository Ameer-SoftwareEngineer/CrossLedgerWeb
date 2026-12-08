namespace CrossLedgerWeb.Shared.Auth;

/// <summary>Operation is a string on the wire (e.g. "HighValueTransfer") rather than the
/// server's StepUpOperation enum, so Shared - referenced by the Blazor client too - never
/// needs to depend on the server-only Application layer. Code is the TOTP path
/// (unchanged); WebAuthnCeremonyToken/WebAuthnAssertionResponseJson are the additive
/// WebAuthn path - Code is simply left empty when submitting a WebAuthn assertion
/// instead.</summary>
public sealed record RequestStepUpTokenRequest(
    string Operation,
    string Code,
    string? WebAuthnCeremonyToken = null,
    string? WebAuthnAssertionResponseJson = null);

public sealed record StepUpTokenResponse(string StepUpToken, DateTimeOffset ExpiresAt);
