using CrossLedgerWeb.Infrastructure.Identity;
using FluentAssertions;

namespace CrossLedgerWeb.Integration.Tests.Identity;

public class SensitiveValueMaskerTests
{
    [Fact]
    public void Mask_redacts_a_numeric_sms_code()
    {
        var masked = SensitiveValueMasker.Mask("Your CrossLedger verification code is 482913");

        masked.Should().NotContain("482913");
        masked.Should().Contain("[REDACTED:");
    }

    [Fact]
    public void Mask_redacts_the_token_query_parameter_in_a_reset_link()
    {
        var masked = SensitiveValueMasker.Mask(
            "Use this link to reset your password: https://app.example.com/reset-password?email=user%40example.com&token=Abc123XYZ-secret_value");

        masked.Should().NotContain("Abc123XYZ-secret_value");
        masked.Should().Contain("email=user%40example.com");
        masked.Should().Contain("[REDACTED:");
    }

    [Fact]
    public void Mask_produces_the_same_fingerprint_for_the_same_value()
    {
        var first = SensitiveValueMasker.Mask("code: 123456");
        var second = SensitiveValueMasker.Mask("code: 123456");

        first.Should().Be(second);
    }

    [Fact]
    public void Mask_produces_different_fingerprints_for_different_values()
    {
        var first = SensitiveValueMasker.Mask("code: 123456");
        var second = SensitiveValueMasker.Mask("code: 654321");

        first.Should().NotBe(second);
    }

    [Fact]
    public void Mask_leaves_ordinary_text_untouched()
    {
        var masked = SensitiveValueMasker.Mask("Hello, this is a plain message with no secrets.");

        masked.Should().Be("Hello, this is a plain message with no secrets.");
    }
}
