using CrossLedgerWeb.Application.Limits;
using CrossLedgerWeb.Application.Payments;
using CrossLedgerWeb.Domain.ValueObjects;
using FluentAssertions;
using FluentValidation.TestHelper;
using Microsoft.Extensions.Options;

namespace CrossLedgerWeb.Application.Tests.Payments;

public class ExecutePayoutCommandValidatorTests
{
    private readonly ExecutePayoutCommandValidator _validator = new(Options.Create(new TransactionLimitsOptions()));

    private static ExecutePayoutCommand ValidCommand() =>
        new(WalletId.New(), "EUR", "DE", 500m, RoutingPreference.Standard, UserId.New(), "idem-key");

    [Fact]
    public void A_well_formed_command_passes()
    {
        var result = _validator.TestValidate(ValidCommand());

        result.ShouldNotHaveAnyValidationErrors();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-10)]
    public void A_non_positive_amount_fails(decimal amount)
    {
        var command = ValidCommand() with { Amount = amount };

        _validator.TestValidate(command).ShouldHaveValidationErrorFor(x => x.Amount);
    }

    [Fact]
    public void An_amount_above_the_configured_maximum_fails()
    {
        var command = ValidCommand() with { Amount = new TransactionLimitsOptions().MaxTransactionAmount + 0.01m };

        _validator.TestValidate(command).ShouldHaveValidationErrorFor(x => x.Amount);
    }

    [Fact]
    public void An_amount_at_the_configured_maximum_passes()
    {
        var command = ValidCommand() with { Amount = new TransactionLimitsOptions().MaxTransactionAmount };

        _validator.TestValidate(command).ShouldNotHaveValidationErrorFor(x => x.Amount);
    }
}
