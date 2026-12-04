using CrossLedgerWeb.Infrastructure.Identity;
using CrossLedgerWeb.Integration.Tests.TestSupport;
using FluentAssertions;

namespace CrossLedgerWeb.Integration.Tests.Identity;

public class DevLogSendersMaskSensitiveValuesTests
{
    [Fact]
    public async Task DevLogSmsSender_never_logs_the_raw_verification_code()
    {
        var logger = new CollectingLogger<DevLogSmsSender>();
        var sender = new DevLogSmsSender(logger);

        await sender.SendAsync("+15550001234", "Your CrossLedger verification code is 482913", CancellationToken.None);

        logger.Messages.Should().ContainSingle();
        logger.Messages[0].Should().NotContain("482913");
    }

    [Fact]
    public async Task DevLogEmailSender_never_logs_the_raw_password_reset_token()
    {
        var logger = new CollectingLogger<DevLogEmailSender>();
        var sender = new DevLogEmailSender(logger);

        await sender.SendAsync(
            "user@example.com",
            "Reset your CrossLedger password",
            "Use this link to reset your password: https://app.example.com/reset-password?email=user%40example.com&token=Abc123XYZ-secret_value",
            CancellationToken.None);

        logger.Messages.Should().ContainSingle();
        logger.Messages[0].Should().NotContain("Abc123XYZ-secret_value");
    }
}
