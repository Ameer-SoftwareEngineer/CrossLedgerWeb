using CrossLedgerWeb.Application.Abstractions;
using CrossLedgerWeb.Application.Admin;
using CrossLedgerWeb.Domain.Security;
using CrossLedgerWeb.Domain.ValueObjects;
using FluentAssertions;
using Moq;

namespace CrossLedgerWeb.Application.Tests.Admin;

public class GetKycDocumentQueryHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly UserId TargetUserId = UserId.New();
    private static readonly UserId AdminUserId = UserId.New();

    private readonly Mock<IUserAdminService> _userAdmin = new();
    private readonly Mock<ISecurityAuditLogRepository> _auditLog = new();
    private readonly Mock<IRequestContextAccessor> _requestContext = new();
    private readonly Mock<IClock> _clock = new();

    public GetKycDocumentQueryHandlerTests()
    {
        _clock.Setup(x => x.UtcNow).Returns(Now);
    }

    private GetKycDocumentQueryHandler CreateHandler() =>
        new(_userAdmin.Object, _auditLog.Object, _requestContext.Object, _clock.Object);

    [Fact]
    public async Task Handle_audit_logs_who_viewed_the_document_when_one_exists()
    {
        var document = new KycDocument("passport.png", "image/png", new byte[] { 1, 2, 3 });
        _userAdmin.Setup(x => x.GetKycDocumentAsync(TargetUserId, It.IsAny<CancellationToken>())).ReturnsAsync(document);

        var result = await CreateHandler().Handle(new GetKycDocumentQuery(TargetUserId, AdminUserId), CancellationToken.None);

        result.Should().Be(document);
        _auditLog.Verify(x => x.RecordAsync(
            It.Is<SecurityAuditEvent>(e => e.UserId == AdminUserId && e.EventType == SecurityEventType.KycDocumentViewed && e.Succeeded),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_does_not_audit_log_when_no_document_is_on_file()
    {
        _userAdmin.Setup(x => x.GetKycDocumentAsync(TargetUserId, It.IsAny<CancellationToken>())).ReturnsAsync((KycDocument?)null);

        var result = await CreateHandler().Handle(new GetKycDocumentQuery(TargetUserId, AdminUserId), CancellationToken.None);

        result.Should().BeNull();
        _auditLog.Verify(x => x.RecordAsync(It.IsAny<SecurityAuditEvent>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}
