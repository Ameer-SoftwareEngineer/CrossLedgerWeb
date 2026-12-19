using MediatR;

namespace CrossLedgerWeb.Application.Admin;

public sealed record ListPayoutsPendingManualQuery : IRequest<IReadOnlyList<PayoutPendingManual>>;
