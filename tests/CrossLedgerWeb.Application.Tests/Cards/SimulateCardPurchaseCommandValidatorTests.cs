using CrossLedgerWeb.Application.Cards;
using CrossLedgerWeb.Application.Limits;
using CrossLedgerWeb.Domain.ValueObjects;
using FluentAssertions;
using FluentValidation.TestHelper;
using Microsoft.Extensions.Options;

namespace CrossLedgerWeb.Application.Tests.Cards;

public class SimulateCardPurchaseCommandValidatorTests
{
    private readonly SimulateCardPurchaseCommandValidator _validator = new(Options.Create(new TransactionLimitsOptions()));

    private static SimulateCardPurchaseCommand ValidCommand() =>
        new(CardId.New(), UserId.New(), "Coffee Shop", 40m, "idem-key");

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
    public void An_empty_merchant_name_fails()
    {
        var command = ValidCommand() with { MerchantName = "" };

        _validator.TestValidate(command).ShouldHaveValidationErrorFor(x => x.MerchantName);
    }

    [Fact]
    public void An_empty_idempotency_key_fails()
    {
        var command = ValidCommand() with { IdempotencyKey = "" };

        _validator.TestValidate(command).ShouldHaveValidationErrorFor(x => x.IdempotencyKey);
    }

    [Fact]
    public void An_amount_above_the_configured_maximum_fails()
    {
        var command = ValidCommand() with { Amount = new TransactionLimitsOptions().MaxTransactionAmount + 0.01m };

        _validator.TestValidate(command).ShouldHaveValidationErrorFor(x => x.Amount);
    }

    [Fact]
    public void A_merchant_category_code_longer_than_four_characters_fails()
    {
        var command = ValidCommand() with { MerchantCategoryCode = "12345" };

        _validator.TestValidate(command).ShouldHaveValidationErrorFor(x => x.MerchantCategoryCode);
    }

    [Theory]
    [InlineData("U")]
    [InlineData("USA")]
    public void A_merchant_country_that_is_not_exactly_two_characters_fails(string country)
    {
        var command = ValidCommand() with { MerchantCountry = country };

        _validator.TestValidate(command).ShouldHaveValidationErrorFor(x => x.MerchantCountry);
    }

    [Fact]
    public void Null_merchant_category_and_country_still_pass()
    {
        var result = _validator.TestValidate(ValidCommand() with { MerchantCategoryCode = null, MerchantCountry = null });

        result.ShouldNotHaveAnyValidationErrors();
    }
}
