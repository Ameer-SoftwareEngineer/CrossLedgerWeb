using CrossLedgerWeb.Api.Security;
using CrossLedgerWeb.Application.Auth;
using CrossLedgerWeb.Application.Wallets;
using CrossLedgerWeb.Domain.ValueObjects;
using CrossLedgerWeb.Shared.Wallets;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace CrossLedgerWeb.Api.Controllers;

[ApiController]
[Route("api/v1/wallets")]
[Authorize(Roles = Roles.Customer)]
[EnableRateLimiting(RateLimiterPolicies.MoneyMovement)]
public sealed class WalletsController : ControllerBase
{
    private readonly IMediator _mediator;

    public WalletsController(IMediator mediator)
    {
        _mediator = mediator;
    }

    [HttpPost]
    [ProducesResponseType<CreateWalletResponse>(StatusCodes.Status201Created)]
    public async Task<ActionResult<CreateWalletResponse>> Create(CreateWalletRequest request, CancellationToken cancellationToken)
    {
        if (!User.TryGetUserId(out var userId))
            return Unauthorized();

        var result = await _mediator.Send(new CreateWalletCommand(userId, request.Currency), cancellationToken);

        var response = new CreateWalletResponse(result.WalletId.Value, result.OwnerId.Value, result.Currency.Code);
        return CreatedAtAction(nameof(GetBalance), new { walletId = response.WalletId }, response);
    }

    /// <summary>404s for a wallet that exists but belongs to someone else, same as for
    /// one that doesn't exist at all - same convention GetTransactions/GetStatement on
    /// this controller already use.</summary>
    [HttpGet("{walletId:guid}/balance")]
    [ProducesResponseType<WalletBalanceResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<WalletBalanceResponse>> GetBalance(Guid walletId, CancellationToken cancellationToken)
    {
        if (!User.TryGetUserId(out var userId))
            return Unauthorized();

        var balance = await _mediator.Send(new GetWalletBalanceQuery(new WalletId(walletId), userId), cancellationToken);

        return Ok(new WalletBalanceResponse(walletId, balance.Amount, balance.Currency.Code));
    }

    /// <summary>Backs the Wallet Dashboard (specification 9) - every wallet the caller
    /// owns, with its derived balance, in one call.</summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<WalletSummaryResponse>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<WalletSummaryResponse>>> GetMine(CancellationToken cancellationToken)
    {
        if (!User.TryGetUserId(out var userId))
            return Unauthorized();

        var wallets = await _mediator.Send(new ListMyWalletsQuery(userId), cancellationToken);

        var response = wallets
            .Select(w => new WalletSummaryResponse(w.WalletId.Value, w.Currency.Code, w.Balance.Amount, w.Status.ToString(), w.FrozenAt, w.FrozenReason))
            .ToList();

        return Ok(response);
    }

    /// <summary>Backs the Transaction History screen (specification 9) - server-side
    /// paged over dbo.usp_GetTransactionHistory (specification 4.1). 404s for a wallet
    /// that exists but belongs to someone else, same as for one that doesn't exist at
    /// all, so this can never be used to probe another user's wallet ids.</summary>
    [HttpGet("{walletId:guid}/transactions")]
    [ProducesResponseType<TransactionHistoryPageResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<TransactionHistoryPageResponse>> GetTransactions(
        Guid walletId,
        [FromQuery] int pageNumber,
        [FromQuery] int pageSize,
        [FromQuery] DateTimeOffset? fromDate,
        [FromQuery] DateTimeOffset? toDate,
        CancellationToken cancellationToken)
    {
        if (!User.TryGetUserId(out var userId))
            return Unauthorized();

        var page = await _mediator.Send(
            new GetTransactionHistoryQuery(
                new WalletId(walletId),
                userId,
                pageNumber <= 0 ? 1 : pageNumber,
                pageSize <= 0 ? 20 : pageSize,
                fromDate,
                toDate),
            cancellationToken);

        var response = new TransactionHistoryPageResponse(
            page.Entries
                .Select(e => new TransactionHistoryEntryResponse(
                    e.Id.Value, e.TransferId.Value, e.Direction.ToString(), e.Amount.Amount, e.Amount.Currency.Code, e.SignedAmount.Amount, e.PostedAt))
                .ToList(),
            page.TotalCount,
            page.PageNumber,
            page.PageSize);

        return Ok(response);
    }

    /// <summary>Specification 4.1's usp_GetAccountStatement - an opening balance plus a
    /// running balance per entry, computed in SQL via a window function rather than
    /// accumulated here. Same 404-for-both convention as GetTransactions.</summary>
    [HttpGet("{walletId:guid}/statement")]
    [ProducesResponseType<AccountStatementResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<AccountStatementResponse>> GetStatement(
        Guid walletId, [FromQuery] DateTimeOffset fromDate, [FromQuery] DateTimeOffset toDate, CancellationToken cancellationToken)
    {
        if (!User.TryGetUserId(out var userId))
            return Unauthorized();

        var statement = await _mediator.Send(new GetAccountStatementQuery(new WalletId(walletId), userId, fromDate, toDate), cancellationToken);

        var response = new AccountStatementResponse(
            statement.Currency.Code,
            statement.OpeningBalance,
            statement.Entries
                .Select(e => new AccountStatementEntryResponse(
                    e.Id.Value, e.TransferId.Value, e.Direction.ToString(), e.Amount.Amount, e.PostedAt, e.RunningBalance))
                .ToList());

        return Ok(response);
    }
}
