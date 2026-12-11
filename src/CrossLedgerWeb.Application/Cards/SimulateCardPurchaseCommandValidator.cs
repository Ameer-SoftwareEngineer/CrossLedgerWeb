using CrossLedgerWeb.Application.Limits;
using FluentValidation;
using Microsoft.Extensions.Options;

namespace CrossLedgerWeb.Application.Cards;

public sealed class SimulateCardPurchaseCommandValidator : AbstractValidator<SimulateCardPurchaseCommand>
{
    public SimulateCardPurchaseCommandValidator(IOptions<TransactionLimitsOptions> limits)
    {
        RuleFor(x => x.CardId.Value).NotEmpty();
        RuleFor(x => x.MerchantName).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Amount).GreaterThan(0m).LessThanOrEqualTo(limits.Value.MaxTransactionAmount);
        RuleFor(x => x.IdempotencyKey).NotEmpty().MaximumLength(128);
        RuleFor(x => x.MerchantCategoryCode).MaximumLength(4).When(x => x.MerchantCategoryCode is not null);
        RuleFor(x => x.MerchantCountry).Length(2).When(x => x.MerchantCountry is not null);
    }
}
