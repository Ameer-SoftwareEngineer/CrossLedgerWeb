using System.Text.Json;
using CrossLedgerWeb.Application.Abstractions;
using CrossLedgerWeb.Domain.ValueObjects;
using Fido2NetLib;
using Fido2NetLib.Objects;

namespace CrossLedgerWeb.Infrastructure.Identity;

/// <summary>Wraps Fido2NetLib (the Fido2/Fido2.AspNet 3.0.1 packages) - mirrors how
/// TotpProvider wraps Otp.NET, so Application never references the library directly.
/// Fido2User.Id is always this account's own UserId as raw Guid bytes (ToByteArray), both
/// at registration and when checking an assertion's own claimed user handle below - the
/// two must stay byte-for-byte consistent since the authenticator echoes back whatever
/// bytes it was given at registration.</summary>
public sealed class WebAuthnService : IWebAuthnService
{
    private readonly IFido2 _fido2;

    public WebAuthnService(IFido2 fido2)
    {
        _fido2 = fido2;
    }

    public WebAuthnCeremonyOptions BeginRegistration(UserId userId, string email, IReadOnlyList<WebAuthnCredentialDescriptor> excludeCredentials)
    {
        var user = new Fido2User
        {
            Id = userId.Value.ToByteArray(),
            Name = email,
            DisplayName = email,
        };

        var exclude = excludeCredentials
            .Select(c => new PublicKeyCredentialDescriptor(c.CredentialId))
            .ToList();

        // RequireResidentKey: false - logins always present an account-scoped
        // allowCredentials list (never the "usernameless" discoverable-credential flow),
        // so no resident/discoverable key is required of the authenticator.
        var authenticatorSelection = new AuthenticatorSelection
        {
            UserVerification = UserVerificationRequirement.Preferred,
            RequireResidentKey = false,
        };

        var options = _fido2.RequestNewCredential(
            user, exclude, authenticatorSelection, AttestationConveyancePreference.None);

        return new WebAuthnCeremonyOptions(options.ToJson());
    }

    public async Task<WebAuthnRegistrationOutcome> CompleteRegistrationAsync(
        string attestationResponseJson,
        string optionsJson,
        Func<byte[], CancellationToken, Task<bool>> isCredentialIdUnique,
        CancellationToken cancellationToken)
    {
        AuthenticatorAttestationRawResponse rawResponse;
        CredentialCreateOptions originalOptions;
        try
        {
            rawResponse = JsonSerializer.Deserialize<AuthenticatorAttestationRawResponse>(attestationResponseJson)
                ?? throw new InvalidOperationException("The attestation response was empty.");
            originalOptions = CredentialCreateOptions.FromJson(optionsJson);
        }
        catch (Exception ex)
        {
            return WebAuthnRegistrationOutcome.Failed(ex.Message);
        }

        try
        {
            var result = await _fido2.MakeNewCredentialAsync(
                rawResponse,
                originalOptions,
                (p, ct) => isCredentialIdUnique(p.CredentialId, ct),
                cancellationToken: cancellationToken);

            if (result.Status != "ok" || result.Result is null)
                return WebAuthnRegistrationOutcome.Failed(result.ErrorMessage ?? "Registration verification failed.");

            var success = result.Result;
            return new WebAuthnRegistrationOutcome(
                Success: true,
                CredentialId: success.CredentialId,
                PublicKey: success.PublicKey,
                SignatureCounter: success.Counter,
                AaGuid: success.Aaguid,
                CredentialType: success.CredType,
                ErrorMessage: null);
        }
        catch (Exception ex)
        {
            return WebAuthnRegistrationOutcome.Failed(ex.Message);
        }
    }

    public WebAuthnCeremonyOptions BeginAssertion(IReadOnlyList<WebAuthnCredentialDescriptor> allowCredentials)
    {
        var allow = allowCredentials
            .Select(c => new PublicKeyCredentialDescriptor(c.CredentialId))
            .ToList();

        var options = _fido2.GetAssertionOptions(allow, UserVerificationRequirement.Preferred);

        return new WebAuthnCeremonyOptions(options.ToJson());
    }

    public async Task<WebAuthnAssertionOutcome> CompleteAssertionAsync(
        UserId expectedUserId,
        string assertionResponseJson,
        string optionsJson,
        IReadOnlyList<WebAuthnCredentialDescriptor> candidateCredentials,
        CancellationToken cancellationToken)
    {
        AuthenticatorAssertionRawResponse rawResponse;
        AssertionOptions originalOptions;
        try
        {
            rawResponse = JsonSerializer.Deserialize<AuthenticatorAssertionRawResponse>(assertionResponseJson)
                ?? throw new InvalidOperationException("The assertion response was empty.");
            originalOptions = AssertionOptions.FromJson(optionsJson);
        }
        catch (Exception ex)
        {
            return WebAuthnAssertionOutcome.Failed(ex.Message);
        }

        // Fido2NetLib verifies against exactly one stored public key/counter pair per
        // call - it doesn't search a candidate list, so the one the response claims to
        // be (by its raw credential ID) has to be resolved here, first.
        var matched = candidateCredentials.FirstOrDefault(c => c.CredentialId.SequenceEqual(rawResponse.Id));
        if (matched is null)
            return WebAuthnAssertionOutcome.Failed("Unrecognized security key.");

        var expectedUserIdBytes = expectedUserId.Value.ToByteArray();

        try
        {
            var result = await _fido2.MakeAssertionAsync(
                rawResponse,
                originalOptions,
                matched.PublicKey,
                matched.SignatureCounter,
                (p, ct) => Task.FromResult(p.UserHandle is null || p.UserHandle.SequenceEqual(expectedUserIdBytes)),
                cancellationToken: cancellationToken);

            if (result.Status != "ok")
                return WebAuthnAssertionOutcome.Failed(result.ErrorMessage ?? "Assertion verification failed.");

            return new WebAuthnAssertionOutcome(Success: true, MatchedCredentialId: result.CredentialId, NewSignatureCounter: result.Counter, ErrorMessage: null);
        }
        catch (Exception ex)
        {
            return WebAuthnAssertionOutcome.Failed(ex.Message);
        }
    }
}
