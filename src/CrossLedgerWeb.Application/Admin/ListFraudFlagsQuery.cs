using CrossLedgerWeb.Application.Abstractions;
using CrossLedgerWeb.Domain.Fraud;
using MediatR;

namespace CrossLedgerWeb.Application.Admin;

public sealed record ListFraudFlagsQuery(int PageNumber, int PageSize, FraudFlagStatus? Status) : IRequest<FraudFlagPage>;
