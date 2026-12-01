using CrossLedgerWeb.Application.Abstractions;
using MediatR;

namespace CrossLedgerWeb.Application.Admin;

public sealed class ListFraudFlagsQueryHandler : IRequestHandler<ListFraudFlagsQuery, FraudFlagPage>
{
    private readonly IFraudFlagRepository _fraudFlags;

    public ListFraudFlagsQueryHandler(IFraudFlagRepository fraudFlags)
    {
        _fraudFlags = fraudFlags;
    }

    public Task<FraudFlagPage> Handle(ListFraudFlagsQuery request, CancellationToken cancellationToken) =>
        _fraudFlags.ListAsync(
            request.PageNumber <= 0 ? 1 : request.PageNumber,
            request.PageSize <= 0 ? 20 : request.PageSize,
            request.Status,
            cancellationToken);
}
