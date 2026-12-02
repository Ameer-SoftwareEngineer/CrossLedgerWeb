using CrossLedgerWeb.Application.Abstractions;
using CrossLedgerWeb.Application.Auth;
using CrossLedgerWeb.Application.Exceptions;
using FluentAssertions;
using Moq;

namespace CrossLedgerWeb.Application.Tests.Auth;

public class RequestPasswordResetCommandHandlerTests
{
    private readonly Mock<IIdentityService> _identity = new();
    private readonly Mock<IBotVerificationService> _botVerification = new();

    public RequestPasswordResetCommandHandlerTests()
    {
        _botVerification.Setup(x => x.VerifyAsync(It.IsAny<string?>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
    }

    private RequestPasswordResetCommandHandler CreateHandler() => new(_identity.Object, _botVerification.Object);

    [Fact]
    public async Task Handle_delegates_to_identity_service()
    {
        var handler = CreateHandler();

        await handler.Handle(new RequestPasswordResetCommand("user@example.com"), CancellationToken.None);

        _identity.Verify(x => x.RequestPasswordResetAsync("user@example.com", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_throws_when_bot_verification_fails()
    {
        _botVerification.Setup(x => x.VerifyAsync(It.IsAny<string?>(), It.IsAny<CancellationToken>())).ReturnsAsync(false);
        var handler = CreateHandler();

        var act = () => handler.Handle(new RequestPasswordResetCommand("user@example.com"), CancellationToken.None);

        await act.Should().ThrowAsync<BotVerificationFailedException>();
        _identity.Verify(x => x.RequestPasswordResetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}
