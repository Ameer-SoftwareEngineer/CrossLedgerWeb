using CrossLedgerWeb.Application.Limits;
using FluentValidation;
using Microsoft.Extensions.Options;

namespace CrossLedgerWeb.Application.Cards;

public sealed class TopUpCardCommandValidator : AbstractValidator<TopUpCardCommand>
{
    public TopUpCardCommandValidator(IOptions<TransactionLimitsOptions> limits)
    {
        RuleFor(x => x.CardId.Value).NotEmpty();
        RuleFor(x => x.SourceWalletId.Value).NotEmpty();
        RuleFor(x => x.Amount).GreaterThan(0m).LessThanOrEqualTo(limits.Value.MaxTransactionAmount);
        RuleFor(x => x.IdempotencyKey).NotEmpty().MaximumLength(128);
    }
}
