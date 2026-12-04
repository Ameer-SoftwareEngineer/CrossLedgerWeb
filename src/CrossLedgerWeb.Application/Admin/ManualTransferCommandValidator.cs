using CrossLedgerWeb.Application.Limits;
using FluentValidation;
using Microsoft.Extensions.Options;

namespace CrossLedgerWeb.Application.Admin;

public sealed class ManualTransferCommandValidator : AbstractValidator<ManualTransferCommand>
{
    public ManualTransferCommandValidator(IOptions<TransactionLimitsOptions> limits)
    {
        RuleFor(x => x.SourceWalletId.Value).NotEmpty();
        RuleFor(x => x.TargetWalletId.Value).NotEmpty();

        RuleFor(x => x.TargetWalletId)
            .NotEqual(x => x.SourceWalletId)
            .WithMessage("Source and target wallet must be different.");

        RuleFor(x => x.SourceAmount).GreaterThan(0m).LessThanOrEqualTo(limits.Value.MaxTransactionAmount);
        RuleFor(x => x.TargetAmount).GreaterThan(0m).LessThanOrEqualTo(limits.Value.MaxTransactionAmount);

        RuleFor(x => x.IdempotencyKey)
            .NotEmpty()
            .MaximumLength(128);
    }
}
