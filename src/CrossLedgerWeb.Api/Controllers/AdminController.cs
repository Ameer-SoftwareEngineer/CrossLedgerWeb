using CrossLedgerWeb.Api.Security;
using CrossLedgerWeb.Application.Admin;
using CrossLedgerWeb.Application.Auth;
using CrossLedgerWeb.Domain.Cards;
using CrossLedgerWeb.Domain.Fraud;
using CrossLedgerWeb.Domain.ValueObjects;
using CrossLedgerWeb.Shared.Admin;
using CrossLedgerWeb.Shared.Cards;
using CrossLedgerWeb.Shared.Payments;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace CrossLedgerWeb.Api.Controllers;

/// <summary>Specification 9's Admin Console - the RBAC proof: every action here is
/// Admin-only, and nothing anywhere else in this API requires the Admin role, so a
/// Customer-authenticated caller hitting any of these gets a clean 403, not a 404 or a
/// silently-scoped result.</summary>
[ApiController]
[Route("api/v1/admin")]
[Authorize(Roles = Roles.Admin)]
[EnableRateLimiting(RateLimiterPolicies.AdminAction)]
public sealed class AdminController : ControllerBase
{
    private readonly IMediator _mediator;

    public AdminController(IMediator mediator)
    {
        _mediator = mediator;
    }

    [HttpGet("users")]
    [ProducesResponseType<IReadOnlyList<UserSummaryResponse>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<UserSummaryResponse>>> ListUsers(CancellationToken cancellationToken)
    {
        var users = await _mediator.Send(new ListUsersQuery(), cancellationToken);

        var response = users
            .Select(u => new UserSummaryResponse(u.Id.Value, u.Email, u.Roles, u.IsLockedOut))
            .ToList();

        return Ok(response);
    }

    [HttpPut("users/{userId:guid}/roles")]
    public async Task<IActionResult> SetUserRoles(Guid userId, SetUserRolesRequest request, CancellationToken cancellationToken)
    {
        if (!User.TryGetUserId(out var adminUserId))
            return Unauthorized();

        await _mediator.Send(new SetUserRolesCommand(new UserId(userId), request.Roles, adminUserId), cancellationToken);
        return NoContent();
    }

    /// <summary>Clears ASP.NET Identity's lockout end date and resets the failed-access
    /// counter - previously the Users tab could only ever show a "Locked" chip, with no
    /// admin action to do anything about it (the lockout otherwise only clears itself
    /// after 15 minutes).</summary>
    [HttpPost("users/{userId:guid}/unlock")]
    public async Task<IActionResult> UnlockUser(Guid userId, CancellationToken cancellationToken)
    {
        if (!User.TryGetUserId(out var adminUserId))
            return Unauthorized();

        await _mediator.Send(new UnlockUserCommand(new UserId(userId), adminUserId), cancellationToken);
        return NoContent();
    }

    [HttpGet("registrations/pending")]
    [ProducesResponseType<IReadOnlyList<PendingRegistrationResponse>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<PendingRegistrationResponse>>> ListPendingRegistrations(CancellationToken cancellationToken)
    {
        var pending = await _mediator.Send(new ListPendingRegistrationsQuery(), cancellationToken);

        var response = pending
            .Select(p => new PendingRegistrationResponse(
                p.Id.Value, p.Email, p.FirstName, p.MiddleName, p.LastName, p.PhoneNumber, p.DateOfBirth, p.Address, p.PermanentAddress,
                p.City, p.StateProvince, p.Country, p.ProofOfAddressDocumentType, p.ProofOfAddressFileName, p.SubmittedAt))
            .ToList();

        return Ok(response);
    }

    [HttpGet("registrations/{userId:guid}/document")]
    public async Task<IActionResult> GetKycDocument(Guid userId, CancellationToken cancellationToken)
    {
        if (!User.TryGetUserId(out var adminUserId))
            return Unauthorized();

        var document = await _mediator.Send(new GetKycDocumentQuery(new UserId(userId), adminUserId), cancellationToken);
        if (document is null)
            return NotFound();

        return File(document.Content, document.ContentType, document.FileName);
    }

    [HttpPost("registrations/{userId:guid}/approve")]
    public async Task<IActionResult> ApproveRegistration(Guid userId, CancellationToken cancellationToken)
    {
        if (!User.TryGetUserId(out var adminUserId))
            return Unauthorized();

        await _mediator.Send(new ApproveRegistrationCommand(new UserId(userId), adminUserId), cancellationToken);
        return NoContent();
    }

    [HttpPost("registrations/{userId:guid}/reject")]
    public async Task<IActionResult> RejectRegistration(Guid userId, CancellationToken cancellationToken)
    {
        if (!User.TryGetUserId(out var adminUserId))
            return Unauthorized();

        await _mediator.Send(new RejectRegistrationCommand(new UserId(userId), adminUserId), cancellationToken);
        return NoContent();
    }

    [HttpGet("card-requests/pending")]
    [ProducesResponseType<IReadOnlyList<PendingCardRequestResponse>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<PendingCardRequestResponse>>> ListPendingCardRequests(CancellationToken cancellationToken)
    {
        var pending = await _mediator.Send(new ListPendingCardRequestsQuery(), cancellationToken);

        var response = pending
            .Select(c => new PendingCardRequestResponse(
                c.Id.Value, c.OwnerId.Value, c.OwnerEmail, c.Currency, c.CardType.ToString(), c.CardholderName, c.SourceOfFunds.ToString(),
                c.EstimatedGrossAnnualIncome, c.EstimatedNetWorth, c.IsActivelyEmployed, c.EmployerCompanyName, c.JobTitle,
                ToAddressDto(c.RegisteredAddress), ToAddressDto(c.ShippingAddress), c.RequestedAt))
            .ToList();

        return Ok(response);
    }

    [HttpPost("card-requests/{cardId:guid}/approve")]
    public async Task<IActionResult> ApproveCardRequest(Guid cardId, CancellationToken cancellationToken)
    {
        if (!User.TryGetUserId(out var adminUserId))
            return Unauthorized();

        await _mediator.Send(new ApproveCardRequestCommand(new CardId(cardId), adminUserId), cancellationToken);
        return NoContent();
    }

    [HttpPost("card-requests/{cardId:guid}/reject")]
    public async Task<IActionResult> RejectCardRequest(Guid cardId, CancellationToken cancellationToken)
    {
        if (!User.TryGetUserId(out var adminUserId))
            return Unauthorized();

        await _mediator.Send(new RejectCardRequestCommand(new CardId(cardId), adminUserId), cancellationToken);
        return NoContent();
    }

    private static CardAddressDto ToAddressDto(CardAddress address) =>
        new(address.Street, address.Number, address.State, address.Postcode, address.City, address.Country);

    /// <summary>Physical cards still awaiting a shipping action, or delivered but not yet
    /// activated (specification 12.4/19's "Card Fulfillment" tab).</summary>
    [HttpGet("cards/awaiting-fulfillment")]
    [ProducesResponseType<IReadOnlyList<CardFulfillmentSummaryResponse>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<CardFulfillmentSummaryResponse>>> ListCardsAwaitingFulfillment(CancellationToken cancellationToken)
    {
        var cards = await _mediator.Send(new ListCardsAwaitingFulfillmentQuery(), cancellationToken);

        var response = cards
            .Select(c => new CardFulfillmentSummaryResponse(
                c.CardId.Value, c.OwnerId.Value, c.OwnerEmail, c.CardholderName, c.FulfillmentStatus.ToString(),
                c.ShippingCarrier, c.TrackingNumber, ToAddressDto(c.ShippingAddress), c.IssuedAt))
            .ToList();

        return Ok(response);
    }

    [HttpPost("cards/{cardId:guid}/ship")]
    public async Task<IActionResult> MarkCardShipped(Guid cardId, MarkCardShippedRequest request, CancellationToken cancellationToken)
    {
        if (!User.TryGetUserId(out var adminUserId))
            return Unauthorized();

        await _mediator.Send(new MarkCardShippedCommand(new CardId(cardId), request.Carrier, request.TrackingNumber, adminUserId), cancellationToken);
        return NoContent();
    }

    [HttpPost("cards/{cardId:guid}/deliver")]
    public async Task<IActionResult> MarkCardDelivered(Guid cardId, CancellationToken cancellationToken)
    {
        if (!User.TryGetUserId(out var adminUserId))
            return Unauthorized();

        await _mediator.Send(new MarkCardDeliveredCommand(new CardId(cardId), adminUserId), cancellationToken);
        return NoContent();
    }

    [HttpPost("cards/{cardId:guid}/return")]
    public async Task<IActionResult> MarkCardReturned(Guid cardId, CancellationToken cancellationToken)
    {
        if (!User.TryGetUserId(out var adminUserId))
            return Unauthorized();

        await _mediator.Send(new MarkCardReturnedCommand(new CardId(cardId), adminUserId), cancellationToken);
        return NoContent();
    }

    [HttpPost("cards/{cardId:guid}/fail-delivery")]
    public async Task<IActionResult> MarkCardFailed(Guid cardId, CancellationToken cancellationToken)
    {
        if (!User.TryGetUserId(out var adminUserId))
            return Unauthorized();

        await _mediator.Send(new MarkCardFailedCommand(new CardId(cardId), adminUserId), cancellationToken);
        return NoContent();
    }

    /// <summary>Authorization holds stuck on an over-capture the card wallet couldn't
    /// cover (specification 12.3's "partial and incremental captures" taken to its unhappy
    /// extreme) - CaptureCardAuthorizationCommandHandler's own doc comment covers why this
    /// exists instead of a silent log line.</summary>
    [HttpGet("cards/authorizations/pending-manual-review")]
    [ProducesResponseType<IReadOnlyList<CardAuthorizationPendingManualReviewResponse>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<CardAuthorizationPendingManualReviewResponse>>> ListCardAuthorizationsPendingManualReview(CancellationToken cancellationToken)
    {
        var pending = await _mediator.Send(new ListCardAuthorizationsPendingManualReviewQuery(), cancellationToken);

        var response = pending
            .Select(p => new CardAuthorizationPendingManualReviewResponse(
                p.CardAuthorizationId.Value, p.CardId.Value, p.CardholderName, p.MerchantName, p.Amount, p.CurrencyCode,
                p.AttemptedCaptureAmount, p.ManualReviewReason, p.DecidedAt, p.ManualReviewFlaggedAt))
            .ToList();

        return Ok(response);
    }

    /// <summary>A deliberate acknowledgment only - see
    /// CardAuthorizationHoldStatus.ManuallyResolved's own doc comment for why this never
    /// moves money.</summary>
    [HttpPost("cards/authorizations/{cardAuthorizationId:guid}/resolve-manual-review")]
    public async Task<IActionResult> ResolveCardAuthorizationManualReview(Guid cardAuthorizationId, CancellationToken cancellationToken)
    {
        if (!User.TryGetUserId(out var adminUserId))
            return Unauthorized();

        await _mediator.Send(new ResolveCardAuthorizationManualReviewCommand(new CardAuthorizationId(cardAuthorizationId), adminUserId), cancellationToken);
        return NoContent();
    }

    /// <summary>Payouts whose provider chain was exhausted (specification 5.4/5.5) - funds
    /// stay reserved, not silently un-debited, but with no automatic path back to the
    /// customer until an admin resolves it here.</summary>
    [HttpGet("payouts/pending-manual")]
    [ProducesResponseType<IReadOnlyList<PayoutPendingManualResponse>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<PayoutPendingManualResponse>>> ListPayoutsPendingManual(CancellationToken cancellationToken)
    {
        var pending = await _mediator.Send(new ListPayoutsPendingManualQuery(), cancellationToken);

        var response = pending
            .Select(p => new PayoutPendingManualResponse(
                p.PayoutId.Value, p.TransferId.Value, p.SourceWalletId.Value, p.OwnerEmail,
                p.Amount, p.CurrencyCode, p.LastProviderTried?.ToString(), p.UpdatedAt))
            .ToList();

        return Ok(response);
    }

    /// <summary>Unlike resolving a card authorization's manual review, this actually moves
    /// money - it reverses the reservation and credits the funds back to the customer's
    /// wallet (see ReversePayoutCommand's own doc comment).</summary>
    [HttpPost("payouts/{payoutId:guid}/reverse")]
    public async Task<IActionResult> ReversePayout(Guid payoutId, CancellationToken cancellationToken)
    {
        if (!User.TryGetUserId(out var adminUserId))
            return Unauthorized();

        await _mediator.Send(new ReversePayoutCommand(new PayoutId(payoutId), adminUserId), cancellationToken);
        return NoContent();
    }

    [HttpGet("provider-health")]
    [ProducesResponseType<IReadOnlyList<ProviderHealthResponse>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<ProviderHealthResponse>>> GetProviderHealth(CancellationToken cancellationToken)
    {
        var health = await _mediator.Send(new GetProviderHealthQuery(), cancellationToken);

        var response = health
            .Select(h => new ProviderHealthResponse(h.ProviderCode.ToString(), h.Status.ToString(), h.CheckedAt))
            .ToList();

        return Ok(response);
    }

    [HttpGet("webhook-events")]
    [ProducesResponseType<WebhookEventPageResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<WebhookEventPageResponse>> ListWebhookEvents(
        [FromQuery] int pageNumber, [FromQuery] int pageSize, CancellationToken cancellationToken)
    {
        var page = await _mediator.Send(new ListWebhookEventsQuery(pageNumber, pageSize), cancellationToken);

        var response = new WebhookEventPageResponse(
            page.Entries.Select(e => new WebhookEventResponse(e.ProviderCode, e.EventId, e.ProcessedAt)).ToList(),
            page.TotalCount,
            page.PageNumber,
            page.PageSize);

        return Ok(response);
    }

    [HttpGet("webhook-deliveries")]
    [ProducesResponseType<WebhookDeliveryPageResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<WebhookDeliveryPageResponse>> ListWebhookDeliveries(
        [FromQuery] int pageNumber, [FromQuery] int pageSize, CancellationToken cancellationToken)
    {
        var page = await _mediator.Send(new ListWebhookDeliveriesQuery(pageNumber, pageSize), cancellationToken);

        var response = new WebhookDeliveryPageResponse(
            page.Entries.Select(e => new WebhookDeliveryResponse(e.EventType, e.SubscriberUrl, e.Succeeded, e.ResponseStatusCode, e.AttemptCount, e.AttemptedAt)).ToList(),
            page.TotalCount,
            page.PageNumber,
            page.PageSize);

        return Ok(response);
    }

    [HttpGet("security-events")]
    [ProducesResponseType<SecurityAuditEventPageResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<SecurityAuditEventPageResponse>> ListSecurityEvents(
        [FromQuery] int pageNumber, [FromQuery] int pageSize, CancellationToken cancellationToken)
    {
        var page = await _mediator.Send(new ListSecurityAuditEventsQuery(pageNumber, pageSize), cancellationToken);

        var response = new SecurityAuditEventPageResponse(
            page.Entries
                .Select(e => new SecurityAuditEventResponse(
                    e.UserId, e.Subject, e.EventType, e.Succeeded, e.FailureReason, e.IpAddress, e.UserAgent, e.OccurredAt))
                .ToList(),
            page.TotalCount,
            page.PageNumber,
            page.PageSize);

        return Ok(response);
    }

    /// <summary>Specification 4.1's usp_ReconcileLedger, run on demand - there is no
    /// scheduled job wired up yet to call this nightly (specification 3.7's Azure
    /// Functions milestone), so an admin triggers the integrity check by hand.</summary>
    [HttpGet("ledger-reconciliation")]
    [ProducesResponseType<IReadOnlyList<LedgerImbalanceResponse>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<LedgerImbalanceResponse>>> ReconcileLedger(CancellationToken cancellationToken)
    {
        var imbalances = await _mediator.Send(new ReconcileLedgerQuery(), cancellationToken);

        var response = imbalances
            .Select(i => new LedgerImbalanceResponse(
                i.CurrencyCode, i.NetAmount,
                i.OffendingTransfers.Select(t => new TransferImbalanceResponse(t.TransferId, t.NetAmount)).ToList()))
            .ToList();

        return Ok(response);
    }

    /// <summary>Specification 4.1's usp_GetWalletBalance - a raw-SQL cross-check against
    /// the EF-derived Wallet.Balance, independent of the aggregate.</summary>
    [HttpGet("wallets/{walletId:guid}/balance")]
    [ProducesResponseType<WalletBalanceResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<WalletBalanceResponse>> GetWalletBalance(Guid walletId, CancellationToken cancellationToken)
    {
        var balance = await _mediator.Send(new GetWalletBalanceQuery(new WalletId(walletId)), cancellationToken);
        return Ok(new WalletBalanceResponse(balance.Currency.Code, balance.Balance));
    }

    /// <summary>Specification 4.1's usp_PostTransfer - an admin-only direct transfer
    /// between two wallets, posted atomically through the stored procedure rather than a
    /// Quote. For support/ops corrections; the regular customer transfer flow is
    /// unaffected.</summary>
    [HttpPost("manual-transfer")]
    [ProducesResponseType<ManualTransferResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<ManualTransferResponse>> PostManualTransfer(
        ManualTransferRequest request,
        [FromHeader(Name = "Idempotency-Key")] string idempotencyKey,
        CancellationToken cancellationToken)
    {
        if (!User.TryGetUserId(out var adminUserId))
            return Unauthorized();

        var result = await _mediator.Send(
            new ManualTransferCommand(
                new WalletId(request.SourceWalletId), new WalletId(request.TargetWalletId),
                request.SourceAmount, request.TargetAmount, adminUserId, idempotencyKey),
            cancellationToken);

        return Ok(new ManualTransferResponse(result.TransferId.Value, result.PostedAt));
    }

    /// <summary>The fraud/threat-monitoring agent's own queryable output (see
    /// RunFraudDetectionCycleCommandHandler's doc comment) - backs the Admin Console's
    /// "Fraud & risk" tab.</summary>
    [HttpGet("fraud-flags")]
    [ProducesResponseType<FraudFlagPageResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<FraudFlagPageResponse>> ListFraudFlags(
        [FromQuery] int pageNumber, [FromQuery] int pageSize, [FromQuery] string? status, CancellationToken cancellationToken)
    {
        FraudFlagStatus? parsedStatus = Enum.TryParse<FraudFlagStatus>(status, ignoreCase: true, out var s) ? s : null;
        var page = await _mediator.Send(new ListFraudFlagsQuery(pageNumber, pageSize, parsedStatus), cancellationToken);

        var response = new FraudFlagPageResponse(
            page.Items
                .Select(e => new FraudFlagResponse(
                    e.Flag.Id.Value, e.Flag.UserId?.Value, e.UserEmail, e.Flag.WalletId?.Value, e.WalletCurrencyCode, e.Flag.SourceIpAddress,
                    e.Flag.FlagType.ToString(), e.Flag.Severity.ToString(), e.Flag.Reason, e.Flag.RaisedAt, e.Flag.Status.ToString(),
                    e.Flag.ResolvedAt, e.Flag.ResolvedByAdminId?.Value, e.ResolvedByAdminEmail, e.Flag.ResolutionNotes, e.Flag.AutoActionTaken))
                .ToList(),
            page.TotalCount,
            page.PageNumber,
            page.PageSize);

        return Ok(response);
    }

    /// <summary>A deliberate acknowledgment only - resolving a flag never unfreezes a
    /// wallet unless UnfreezeWallet is explicitly set (same spirit as
    /// ResolveCardAuthorizationManualReview's own doc comment).</summary>
    [HttpPost("fraud-flags/{fraudFlagId:guid}/resolve")]
    public async Task<IActionResult> ResolveFraudFlag(Guid fraudFlagId, ResolveFraudFlagRequest request, CancellationToken cancellationToken)
    {
        if (!User.TryGetUserId(out var adminUserId))
            return Unauthorized();

        await _mediator.Send(
            new ResolveFraudFlagCommand(new FraudFlagId(fraudFlagId), adminUserId, request.ResolutionNotes, request.UnfreezeWallet),
            cancellationToken);
        return NoContent();
    }
}
