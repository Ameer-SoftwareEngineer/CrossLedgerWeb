namespace CrossLedgerWeb.Shared.Cards;

public sealed record SimulateCardPurchaseRequest(string MerchantName, decimal Amount, string? MerchantCategoryCode = null, string? MerchantCountry = null);
