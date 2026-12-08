using CrossLedgerWeb.Api.Security;
using CrossLedgerWeb.Application.Auth;
using CrossLedgerWeb.Domain.ValueObjects;
using CrossLedgerWeb.Shared.Auth;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace CrossLedgerWeb.Api.Controllers;

/// <summary>WebAuthn/FIDO2 self-service registration and management (any authenticated
/// user, per decision 2 of the WebAuthn plan), plus the unauthenticated login-time and
/// authenticated step-up ceremonies that plug into TwoFactorController's existing
/// VerifyLogin/RequestStepUp actions. Mirrors TwoFactorController's own authorization
/// shape - [Authorize] by default, [AllowAnonymous] only on the login endpoints, which
/// identify the caller through a challenge token instead of an access token.</summary>
[ApiController]
[Route("api/v1/auth/webauthn")]
[Authorize]
public sealed class WebAuthnController : ControllerBase
{
    private readonly IMediator _mediator;

    public WebAuthnController(IMediator mediator)
    {
        _mediator = mediator;
    }

    [HttpPost("register/begin")]
    [ProducesResponseType<BeginWebAuthnRegistrationResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<BeginWebAuthnRegistrationResponse>> BeginRegistration(CancellationToken cancellationToken)
    {
        if (!User.TryGetUserId(out var userId))
            return Unauthorized();

        var email = User.GetEmail();
        if (email is null)
            return Unauthorized();

        var result = await _mediator.Send(new BeginWebAuthnRegistrationCommand(userId, email), cancellationToken);
        return Ok(new BeginWebAuthnRegistrationResponse(result.OptionsJson, result.CeremonyToken));
    }

    [HttpPost("register/complete")]
    [EnableRateLimiting(RateLimiterPolicies.TotpVerification)]
    [ProducesResponseType<WebAuthnCredentialResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<WebAuthnCredentialResponse>> CompleteRegistration(
        CompleteWebAuthnRegistrationRequest request, CancellationToken cancellationToken)
    {
        if (!User.TryGetUserId(out var userId))
            return Unauthorized();

        var result = await _mediator.Send(
            new CompleteWebAuthnRegistrationCommand(userId, request.CeremonyToken, request.AttestationResponseJson, request.Nickname),
            cancellationToken);

        return Ok(ToResponse(result));
    }

    [HttpGet("credentials")]
    [ProducesResponseType<IReadOnlyList<WebAuthnCredentialResponse>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<WebAuthnCredentialResponse>>> ListCredentials(CancellationToken cancellationToken)
    {
        if (!User.TryGetUserId(out var userId))
            return Unauthorized();

        var credentials = await _mediator.Send(new ListMyWebAuthnCredentialsQuery(userId), cancellationToken);
        return Ok(credentials.Select(ToResponse).ToList());
    }

    [HttpDelete("credentials/{credentialId:guid}")]
    public async Task<IActionResult> RemoveCredential(Guid credentialId, CancellationToken cancellationToken)
    {
        if (!User.TryGetUserId(out var userId))
            return Unauthorized();

        await _mediator.Send(new RemoveWebAuthnCredentialCommand(userId, new WebAuthnCredentialId(credentialId)), cancellationToken);
        return NoContent();
    }

    /// <summary>The authenticated counterpart to login/begin below - the caller already
    /// has a session here, so TwoFactorController's RequestStepUp action (not a new
    /// endpoint on this controller) consumes the resulting ceremony token/response.</summary>
    [HttpPost("step-up/begin")]
    [ProducesResponseType<BeginWebAuthnAssertionResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<BeginWebAuthnAssertionResponse>> BeginStepUp(
        BeginStepUpWebAuthnRequest request, CancellationToken cancellationToken)
    {
        if (!User.TryGetUserId(out var userId))
            return Unauthorized();

        if (!Enum.TryParse<StepUpOperation>(request.Operation, ignoreCase: true, out var operation))
            return BadRequest(new { code = "INVALID_OPERATION", message = $"Unknown step-up operation '{request.Operation}'." });

        var result = await _mediator.Send(new BeginStepUpWebAuthnCommand(userId, operation), cancellationToken);
        return Ok(new BeginWebAuthnAssertionResponse(result.OptionsJson, result.CeremonyToken));
    }

    // ---- Login 2FA (specification 9) - the caller has no access token yet at this
    // point, only the challenge token LoginChallengeResponse gave it, mirroring
    // TwoFactorController's own login/* actions. ----

    [HttpPost("login/begin")]
    [AllowAnonymous]
    [ProducesResponseType<BeginWebAuthnAssertionResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<BeginWebAuthnAssertionResponse>> BeginLogin(
        BeginTwoFactorLoginWebAuthnRequest request, CancellationToken cancellationToken)
    {
        var result = await _mediator.Send(new BeginTwoFactorLoginWebAuthnCommand(request.ChallengeToken), cancellationToken);
        return Ok(new BeginWebAuthnAssertionResponse(result.OptionsJson, result.CeremonyToken));
    }

    [HttpPost("login/enroll/begin")]
    [AllowAnonymous]
    [ProducesResponseType<BeginWebAuthnRegistrationResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<BeginWebAuthnRegistrationResponse>> BeginLoginEnrollment(
        BeginTwoFactorLoginWebAuthnSetupRequest request, CancellationToken cancellationToken)
    {
        var result = await _mediator.Send(new BeginTwoFactorLoginWebAuthnSetupCommand(request.ChallengeToken), cancellationToken);
        return Ok(new BeginWebAuthnRegistrationResponse(result.OptionsJson, result.CeremonyToken));
    }

    [HttpPost("login/enroll/complete")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimiterPolicies.TotpVerification)]
    [ProducesResponseType<WebAuthnLoginSetupResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<WebAuthnLoginSetupResponse>> CompleteLoginEnrollment(
        ConfirmTwoFactorLoginWebAuthnSetupRequest request, CancellationToken cancellationToken)
    {
        var result = await _mediator.Send(
            new ConfirmTwoFactorLoginWebAuthnSetupCommand(
                request.ChallengeToken, request.CeremonyToken, request.AttestationResponseJson, request.Nickname),
            cancellationToken);

        var tokens = new TokenResponse(
            result.Tokens.AccessToken, result.Tokens.AccessTokenExpiresAt, result.Tokens.RefreshToken,
            result.Tokens.RefreshTokenExpiresAt, result.Tokens.TrustedDeviceToken);

        return Ok(new WebAuthnLoginSetupResponse(tokens, ToResponse(result.Credential)));
    }

    private static WebAuthnCredentialResponse ToResponse(WebAuthnCredentialSummary summary) =>
        new(summary.Id.Value, summary.Nickname, summary.CreatedAt, summary.LastUsedAt);
}
