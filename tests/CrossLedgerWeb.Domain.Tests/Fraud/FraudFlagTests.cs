using CrossLedgerWeb.Domain.Exceptions;
using CrossLedgerWeb.Domain.Fraud;
using CrossLedgerWeb.Domain.ValueObjects;
using FluentAssertions;

namespace CrossLedgerWeb.Domain.Tests.Fraud;

public class FraudFlagTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;
    private static readonly UserId SomeUser = UserId.New();
    private static readonly UserId AdminUser = UserId.New();

    private static FraudFlag NewFlag(UserId? userId = null, WalletId? walletId = null, string? sourceIpAddress = null) =>
        new(FraudFlagId.New(), FraudFlagType.VelocitySpike, FraudFlagSeverity.High, "6 outbound transfers in 10 minutes",
            Now, userId ?? SomeUser, walletId, sourceIpAddress);

    [Fact]
    public void Construction_requires_a_non_empty_reason()
    {
        var act = () => new FraudFlag(FraudFlagId.New(), FraudFlagType.VelocitySpike, FraudFlagSeverity.High, "   ", Now, SomeUser, null, null);

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Construction_requires_at_least_one_identifying_field()
    {
        var act = () => new FraudFlag(FraudFlagId.New(), FraudFlagType.CredentialStuffing, FraudFlagSeverity.Medium, "reason", Now, null, null, null);

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Construction_succeeds_with_only_a_source_ip_identified()
    {
        var flag = new FraudFlag(
            FraudFlagId.New(), FraudFlagType.CredentialStuffing, FraudFlagSeverity.Medium, "5 distinct accounts from one IP",
            Now, userId: null, walletId: null, sourceIpAddress: "203.0.113.5");

        flag.Status.Should().Be(FraudFlagStatus.Open);
        flag.UserId.Should().BeNull();
        flag.SourceIpAddress.Should().Be("203.0.113.5");
    }

    [Fact]
    public void A_new_flag_starts_open_with_no_resolution_or_auto_action()
    {
        var flag = NewFlag();

        flag.Status.Should().Be(FraudFlagStatus.Open);
        flag.ResolvedAt.Should().BeNull();
        flag.ResolvedByAdminId.Should().BeNull();
        flag.AutoActionTaken.Should().BeNull();
    }

    [Fact]
    public void RecordAutoAction_sets_the_action_before_any_resolution()
    {
        var flag = NewFlag();

        flag.RecordAutoAction("WalletFrozen");

        flag.AutoActionTaken.Should().Be("WalletFrozen");
    }

    [Fact]
    public void RecordAutoAction_joins_multiple_actions_with_a_plus()
    {
        var flag = NewFlag();

        flag.RecordAutoAction("TrustedDevicesRevoked");
        flag.RecordAutoAction("WalletFrozen");

        flag.AutoActionTaken.Should().Be("TrustedDevicesRevoked+WalletFrozen");
    }

    [Fact]
    public void RecordAutoAction_rejects_an_empty_description()
    {
        var flag = NewFlag();

        var act = () => flag.RecordAutoAction(" ");

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Resolve_transitions_an_open_flag_and_records_who_resolved_it()
    {
        var flag = NewFlag();
        var resolvedAt = Now.AddMinutes(5);

        flag.Resolve(AdminUser, "false positive - known travel", resolvedAt);

        flag.Status.Should().Be(FraudFlagStatus.Resolved);
        flag.ResolvedAt.Should().Be(resolvedAt);
        flag.ResolvedByAdminId.Should().Be(AdminUser);
        flag.ResolutionNotes.Should().Be("false positive - known travel");
    }

    [Fact]
    public void Resolve_throws_when_the_flag_is_already_resolved()
    {
        var flag = NewFlag();
        flag.Resolve(AdminUser, null, Now.AddMinutes(5));

        var act = () => flag.Resolve(AdminUser, null, Now.AddMinutes(10));

        act.Should().Throw<InvalidFraudFlagStateException>();
    }
}
