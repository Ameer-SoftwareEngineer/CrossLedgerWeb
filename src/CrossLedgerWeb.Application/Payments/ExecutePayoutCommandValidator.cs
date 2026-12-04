using CrossLedgerWeb.Application.Limits;
using FluentValidation;
using Microsoft.Extensions.Options;

namespace CrossLedgerWeb.Application.Payments;

public sealed class ExecutePayoutCommandValidator : AbstractValidator<ExecutePayoutCommand>
{
    public ExecutePayoutCommandValidator(IOptions<TransactionLimitsOptions> limits)
    {
        RuleFor(x => x.SourceWalletId.Value).NotEmpty();
        RuleFor(x => x.TargetCurrencyCode).NotEmpty().Length(3);
        RuleFor(x => x.DestinationCountry).NotEmpty();
        RuleFor(x => x.Amount).GreaterThan(0m).LessThanOrEqualTo(limits.Value.MaxTransactionAmount);
        RuleFor(x => x.IdempotencyKey).NotEmpty().MaximumLength(128);
    }
}
