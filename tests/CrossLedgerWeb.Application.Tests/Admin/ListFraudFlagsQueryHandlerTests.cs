using CrossLedgerWeb.Application.Abstractions;
using CrossLedgerWeb.Application.Admin;
using CrossLedgerWeb.Domain.Fraud;
using CrossLedgerWeb.Domain.ValueObjects;
using FluentAssertions;
using Moq;

namespace CrossLedgerWeb.Application.Tests.Admin;

public class ListFraudFlagsQueryHandlerTests
{
    private readonly Mock<IFraudFlagRepository> _fraudFlags = new();

    private ListFraudFlagsQueryHandler CreateHandler() => new(_fraudFlags.Object);

    [Fact]
    public async Task Handle_defaults_an_invalid_page_number_and_size()
    {
        var expected = new FraudFlagPage(Array.Empty<FraudFlag>(), 0, 1, 20);
        _fraudFlags.Setup(x => x.ListAsync(1, 20, null, It.IsAny<CancellationToken>())).ReturnsAsync(expected);

        var result = await CreateHandler().Handle(new ListFraudFlagsQuery(PageNumber: 0, PageSize: -5, Status: null), CancellationToken.None);

        result.Should().Be(expected);
    }

    [Fact]
    public async Task Handle_passes_through_a_valid_page_and_status_filter()
    {
        var expected = new FraudFlagPage(Array.Empty<FraudFlag>(), 0, 2, 10);
        _fraudFlags.Setup(x => x.ListAsync(2, 10, FraudFlagStatus.Open, It.IsAny<CancellationToken>())).ReturnsAsync(expected);

        var result = await CreateHandler().Handle(new ListFraudFlagsQuery(2, 10, FraudFlagStatus.Open), CancellationToken.None);

        result.Should().Be(expected);
    }
}
