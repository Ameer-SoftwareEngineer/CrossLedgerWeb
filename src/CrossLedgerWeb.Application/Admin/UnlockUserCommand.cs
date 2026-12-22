using CrossLedgerWeb.Domain.ValueObjects;
using MediatR;

namespace CrossLedgerWeb.Application.Admin;

public sealed record UnlockUserCommand(UserId UserId, UserId AdminUserId) : IRequest;
