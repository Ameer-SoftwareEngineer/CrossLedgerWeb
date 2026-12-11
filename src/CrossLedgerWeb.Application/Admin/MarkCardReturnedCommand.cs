using CrossLedgerWeb.Domain.ValueObjects;
using MediatR;

namespace CrossLedgerWeb.Application.Admin;

/// <summary>Admin-only - a shipped physical card came back return-to-sender.</summary>
public sealed record MarkCardReturnedCommand(CardId CardId, UserId AdminUserId) : IRequest;
