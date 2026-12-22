using System.Text;
using System.Text.Json;
using CrossLedgerWeb.Api.Webhooks;
using CrossLedgerWeb.Application.Abstractions;
using CrossLedgerWeb.Application.Cards;
using CrossLedgerWeb.Domain.Payments;
using CrossLedgerWeb.Providers.Common;
using CrossLedgerWeb.Providers.Stripe;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace CrossLedgerWeb.Api.Controllers;

/// <summary>
/// Receives Stripe Issuing's real-time authorization webhook (specification 12.3) - the
/// synchronous issuing_authorization.request event Stripe sends when a Stripe-issued card
/// is presented, needing an approve/decline decision back within a ~2 second budget, in the
/// HTTP response body itself rather than a follow-up API call. Contract verified directly
/// against docs.stripe.com/issuing/controls/real-time-authorizations: 200 status, JSON body
/// {"approved": bool}, and a Stripe-Version response header or Stripe treats the response as
/// a webhook_error and falls back to its own Autopilot/timeout handling - set here from the
/// installed Stripe.net SDK's own StripeConfiguration.ApiVersion constant so it can never
/// drift out of sync with what this code was actually written against.
///
/// Also receives Stripe's ordinary (non-synchronous) Issuing webhook deliveries at a second
/// route, "events" - specifically issuing_transaction.created, the capture event
/// (specification 12.3/12.4's "Settlement" week). Stripe's own docs are explicit that these
/// two are not the same channel: "Your synchronous webhook is only used for authorization
/// requests. All other notifications are sent to your regular webhook endpoint" - so a
/// capture is never delivered to "authorization" above, and vice versa. Both share the same
/// Stripe:IssuingWebhookSecret and raw-body-read/signature-verify shape, but "events" answers
/// with a plain 200 (no approved field, no Stripe-Version header - that contract is specific
/// to the synchronous authorization endpoint only).
///
/// [AllowAnonymous] for the same reason PaymentWebhooksController is - Stripe cannot present
/// one of our bearer tokens, so the Stripe-Signature check is what stands in for
/// authentication.
/// </summary>
[ApiController]
[Route("api/v1/webhooks/issuing")]
[AllowAnonymous]
public sealed class IssuingWebhooksController : ControllerBase
{
    private readonly IMediator _mediator;
    private readonly IOptions<StripeOptions> _stripeOptions;
    private readonly IProcessedWebhookEventStore _processedEvents;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IClock _clock;

    public IssuingWebhooksController(
        IMediator mediator, IOptions<StripeOptions> stripeOptions, IProcessedWebhookEventStore processedEvents,
        IUnitOfWork unitOfWork, IClock clock)
    {
        _mediator = mediator;
        _stripeOptions = stripeOptions;
        _processedEvents = processedEvents;
        _unitOfWork = unitOfWork;
        _clock = clock;
    }

    /// <summary>Records this webhook into the same admin-visible log PaymentWebhooksController's
    /// deliveries already use (specification 9's "Webhook events" tab) - previously Issuing was
    /// a total blind spot there, unlike the structurally identical payment-webhook path. Only
    /// marks visibility, never gates processing: a duplicate event id just skips the (would-be
    /// PK-violating) insert, it never short-circuits the actual approve/decline or capture logic
    /// below, since this real-time path must always answer Stripe even on a redelivery.</summary>
    private async Task RecordWebhookReceivedAsync(string? eventId, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(eventId))
            return;

        if (await _processedEvents.HasBeenProcessedAsync(ProviderCode.Stripe, eventId, cancellationToken))
            return;

        _processedEvents.MarkProcessed(ProviderCode.Stripe, eventId, _clock.UtcNow);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
    }

    [HttpPost("authorization")]
    public async Task<IActionResult> Authorize(CancellationToken cancellationToken)
    {
        var (verified, rawBody) = await ReadAndVerifyAsync(cancellationToken);
        if (!verified)
            return Unauthorized();

        StripeIssuingWebhookEnvelope? envelope;
        try
        {
            envelope = JsonSerializer.Deserialize<StripeIssuingWebhookEnvelope>(rawBody, JsonOptions);
        }
        catch (JsonException)
        {
            return BadRequest(new { code = "INVALID_PAYLOAD", message = "Webhook body is not valid JSON." });
        }

        await RecordWebhookReceivedAsync(envelope?.Id, cancellationToken);

        var authorization = envelope?.Data?.Object;
        var pendingRequest = authorization?.PendingRequest;

        // Not our event type, or a pending_request-less authorization (already decided,
        // a redelivery of a non-request event, etc.) - decline safely rather than guess.
        if (envelope?.Type != "issuing_authorization.request" || authorization is null || pendingRequest is null)
        {
            SetStripeVersionHeader();
            return Ok(new { approved = false });
        }

        var result = await _mediator.Send(
            new DecideCardAuthorizationCommand(
                authorization.Id,
                authorization.Card.Id,
                pendingRequest.Amount,
                pendingRequest.Currency,
                authorization.MerchantData?.Name ?? "Unknown merchant",
                authorization.MerchantData?.CategoryCode,
                authorization.MerchantData?.Country),
            cancellationToken);

        SetStripeVersionHeader();

        if (!result.Approved)
            return Ok(new { approved = false, metadata = new Dictionary<string, string> { ["decline_reason"] = result.DeclineReason ?? "unknown" } });

        return Ok(new { approved = true });
    }

    [HttpPost("events")]
    public async Task<IActionResult> Events(CancellationToken cancellationToken)
    {
        var (verified, rawBody) = await ReadAndVerifyAsync(cancellationToken);
        if (!verified)
            return Unauthorized();

        StripeIssuingTransactionWebhookEnvelope? envelope;
        try
        {
            envelope = JsonSerializer.Deserialize<StripeIssuingTransactionWebhookEnvelope>(rawBody, JsonOptions);
        }
        catch (JsonException)
        {
            return BadRequest(new { code = "INVALID_PAYLOAD", message = "Webhook body is not valid JSON." });
        }

        await RecordWebhookReceivedAsync(envelope?.Id, cancellationToken);

        var transaction = envelope?.Data?.Object;

        // Only a capture against a known authorization moves anything - refunds, card/
        // cardholder/dispute events and force-captures with no linked authorization are all
        // acknowledged with a plain 200 (Stripe redelivers on anything else) rather than
        // guessed at.
        if (envelope?.Type != "issuing_transaction.created"
            || transaction is null
            || transaction.Type != "capture"
            || string.IsNullOrEmpty(transaction.Authorization))
        {
            return Ok();
        }

        await _mediator.Send(
            new CaptureCardAuthorizationCommand(
                transaction.Authorization,
                transaction.Id,
                Math.Abs(transaction.Amount),
                transaction.Currency),
            cancellationToken);

        return Ok();
    }

    private async Task<(bool Verified, string RawBody)> ReadAndVerifyAsync(CancellationToken cancellationToken)
    {
        Request.EnableBuffering();
        string rawBody;
        using (var reader = new StreamReader(Request.Body, Encoding.UTF8, leaveOpen: true))
        {
            rawBody = await reader.ReadToEndAsync(cancellationToken);
        }
        Request.Body.Position = 0;

        var signature = Request.Headers["Stripe-Signature"].ToString();
        var verified = !string.IsNullOrEmpty(signature)
            && StripeSignatureVerifier.Verify(rawBody, signature, _stripeOptions.Value.IssuingWebhookSecret);

        return (verified, rawBody);
    }

    private void SetStripeVersionHeader() =>
        Response.Headers["Stripe-Version"] = Stripe.StripeConfiguration.ApiVersion;

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
}
