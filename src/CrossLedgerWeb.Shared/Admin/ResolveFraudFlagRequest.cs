namespace CrossLedgerWeb.Shared.Admin;

public sealed record ResolveFraudFlagRequest(string? ResolutionNotes, bool UnfreezeWallet);
