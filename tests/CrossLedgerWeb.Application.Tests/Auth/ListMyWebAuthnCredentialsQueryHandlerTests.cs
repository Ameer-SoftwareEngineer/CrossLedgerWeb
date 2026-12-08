using CrossLedgerWeb.Application.Abstractions;
using CrossLedgerWeb.Application.Auth;
using CrossLedgerWeb.Domain.Auth;
using CrossLedgerWeb.Domain.ValueObjects;
using FluentAssertions;
using Moq;

namespace CrossLedgerWeb.Application.Tests.Auth;

public class ListMyWebAuthnCredentialsQueryHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly UserId User = UserId.New();

    private readonly Mock<IWebAuthnCredentialRepository> _credentials = new();

    private ListMyWebAuthnCredentialsQueryHandler CreateHandler() => new(_credentials.Object);

    [Fact]
    public async Task Handle_orders_credentials_by_last_used_falling_back_to_created_at_newest_first()
    {
        var neverUsed = new WebAuthnCredential(WebAuthnCredentialId.New(), User, [1], [2], 0, null, "public-key", "Never used", Now.AddDays(-5));
        var usedOld = new WebAuthnCredential(WebAuthnCredentialId.New(), User, [3], [4], 0, null, "public-key", "Used long ago", Now.AddDays(-10));
        usedOld.UpdateSignatureCounter(1, Now.AddDays(-3));
        var usedRecent = new WebAuthnCredential(WebAuthnCredentialId.New(), User, [5], [6], 0, null, "public-key", "Used recently", Now.AddDays(-1));
        usedRecent.UpdateSignatureCounter(1, Now);

        _credentials.Setup(x => x.GetByUserIdAsync(User, It.IsAny<CancellationToken>())).ReturnsAsync([neverUsed, usedOld, usedRecent]);
        var handler = CreateHandler();

        var result = await handler.Handle(new ListMyWebAuthnCredentialsQuery(User), CancellationToken.None);

        result.Select(c => c.Nickname).Should().Equal("Used recently", "Used long ago", "Never used");
    }
}
