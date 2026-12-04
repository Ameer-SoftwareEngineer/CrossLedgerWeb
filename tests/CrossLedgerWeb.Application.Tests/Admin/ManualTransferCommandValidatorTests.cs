using CrossLedgerWeb.Application.Admin;
using CrossLedgerWeb.Application.Limits;
using CrossLedgerWeb.Domain.ValueObjects;
using FluentAssertions;
using FluentValidation.TestHelper;
using Microsoft.Extensions.Options;

namespace CrossLedgerWeb.Application.Tests.Admin;

public class ManualTransferCommandValidatorTests
{
    private readonly ManualTransferCommandValidator _validator = new(Options.Create(new TransactionLimitsOptions()));

    private static ManualTransferCommand ValidCommand() =>
        new(WalletId.New(), WalletId.New(), 100m, 100m, UserId.New(), "idem-key");

    [Fact]
    public void A_well_formed_command_passes()
    {
        var result = _validator.TestValidate(ValidCommand());

        result.ShouldNotHaveAnyValidationErrors();
    }

    [Fact]
    public void A_source_amount_above_the_configured_maximum_fails()
    {
        var command = ValidCommand() with { SourceAmount = new TransactionLimitsOptions().MaxTransactionAmount + 0.01m };

        _validator.TestValidate(command).ShouldHaveValidationErrorFor(x => x.SourceAmount);
    }

    [Fact]
    public void A_target_amount_above_the_configured_maximum_fails()
    {
        var command = ValidCommand() with { TargetAmount = new TransactionLimitsOptions().MaxTransactionAmount + 0.01m };

        _validator.TestValidate(command).ShouldHaveValidationErrorFor(x => x.TargetAmount);
    }

    [Fact]
    public void An_amount_at_the_configured_maximum_passes()
    {
        var command = ValidCommand() with
        {
            SourceAmount = new TransactionLimitsOptions().MaxTransactionAmount,
            TargetAmount = new TransactionLimitsOptions().MaxTransactionAmount,
        };

        var result = _validator.TestValidate(command);
        result.ShouldNotHaveValidationErrorFor(x => x.SourceAmount);
        result.ShouldNotHaveValidationErrorFor(x => x.TargetAmount);
    }
}
