using CrossLedgerWeb.Domain.Auth;
using CrossLedgerWeb.Domain.ValueObjects;
using FluentAssertions;

namespace CrossLedgerWeb.Domain.Tests.Auth;

public class WebAuthnCredentialTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    private static WebAuthnCredential CreateCredential() =>
        new(WebAuthnCredentialId.New(), UserId.New(), [1, 2, 3], [4, 5, 6], 0, Guid.NewGuid(), "public-key", "My key", Now);

    [Fact]
    public void A_newly_registered_credential_has_no_last_used_date()
    {
        var credential = CreateCredential();

        credential.LastUsedAt.Should().BeNull();
    }

    [Fact]
    public void UpdateSignatureCounter_advances_the_counter_and_sets_last_used_at()
    {
        var credential = CreateCredential();

        credential.UpdateSignatureCounter(42, Now.AddDays(1));

        credential.SignatureCounter.Should().Be(42u);
        credential.LastUsedAt.Should().Be(Now.AddDays(1));
    }

    [Fact]
    public void Rename_changes_the_nickname()
    {
        var credential = CreateCredential();

        credential.Rename("New nickname");

        credential.Nickname.Should().Be("New nickname");
    }

    [Fact]
    public void Rename_rejects_a_blank_nickname()
    {
        var credential = CreateCredential();

        var act = () => credential.Rename("   ");

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Constructor_rejects_an_empty_credential_id()
    {
        var act = () => new WebAuthnCredential(WebAuthnCredentialId.New(), UserId.New(), [], [4, 5, 6], 0, null, "public-key", "My key", Now);

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Constructor_rejects_an_empty_public_key()
    {
        var act = () => new WebAuthnCredential(WebAuthnCredentialId.New(), UserId.New(), [1, 2, 3], [], 0, null, "public-key", "My key", Now);

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Constructor_rejects_a_blank_nickname()
    {
        var act = () => new WebAuthnCredential(WebAuthnCredentialId.New(), UserId.New(), [1, 2, 3], [4, 5, 6], 0, null, "public-key", "  ", Now);

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Constructor_rejects_a_blank_credential_type()
    {
        var act = () => new WebAuthnCredential(WebAuthnCredentialId.New(), UserId.New(), [1, 2, 3], [4, 5, 6], 0, null, "  ", "My key", Now);

        act.Should().Throw<ArgumentException>();
    }
}
