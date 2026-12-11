using CrossLedgerWeb.Domain.ValueObjects;
using MediatR;

namespace CrossLedgerWeb.Application.Admin;

/// <summary>Admin-only - a shipped physical card's delivery failed (lost in transit, etc).</summary>
public sealed record MarkCardFailedCommand(CardId CardId, UserId AdminUserId) : IRequest;
