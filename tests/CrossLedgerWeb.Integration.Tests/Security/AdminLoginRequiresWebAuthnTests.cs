using System.Net;
using System.Net.Http.Json;
using CrossLedgerWeb.Application.Abstractions;
using CrossLedgerWeb.Application.Auth;
using CrossLedgerWeb.Domain.Auth;
using CrossLedgerWeb.Domain.ValueObjects;
using CrossLedgerWeb.Infrastructure.Identity;
using CrossLedgerWeb.Integration.Tests.TestSupport;
using CrossLedgerWeb.Shared.Auth;
using FluentAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using OtpNet;

namespace CrossLedgerWeb.Integration.Tests.Security;

/// <summary>End-to-end proof that an Admin-role account's old, pre-policy TOTP
/// credential can never be used to finish a login any more (the WebAuthn plan's own
/// non-negotiable): seeds a real Admin user with a legacy, still-enabled TOTP
/// credential, hits the REAL /api/v1/auth/login then /api/v1/auth/2fa/login/verify with
/// Method=Totp and a genuinely correct code, and asserts a real HTTP 403
/// TWO_FACTOR_METHOD_NOT_ALLOWED - exactly like IdorRegressionTests, this exercises the
/// real JwtBearer pipeline, real controllers and real handlers against a real database,
/// not a mocked repository. Needs no IFido2/WebAuthn mocking at all, since it only
/// proves the REJECTION side of the policy.</summary>
public sealed class AdminLoginRequiresWebAuthnTests : IClassFixture<CrossLedgerApiFactory>, IAsyncLifetime
{
    private const string Password = "Test@12345";
    private const string TotpSecret = "JBSWY3DPEHPK3PXP";

    private readonly CrossLedgerApiFactory _factory;
    private HttpClient _client = null!;
    private string _email = null!;

    public AdminLoginRequiresWebAuthnTests(CrossLedgerApiFactory factory)
    {
        _factory = factory;
    }

    public async Task InitializeAsync()
    {
        _client = _factory.CreateApiClient();
        _email = $"admin-{Guid.NewGuid():N}@example.com";

        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var twoFactorCredentials = scope.ServiceProvider.GetRequiredService<ITwoFactorCredentialRepository>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

        var user = new ApplicationUser
        {
            UserName = _email,
            Email = _email,
            EmailConfirmed = true,
            PhoneNumber = "+10000000000",
            PhoneNumberConfirmed = true,
            FirstName = "Test",
            LastName = "Admin",
            DateOfBirth = new DateOnly(1990, 1, 1),
            Address = "N/A",
            PermanentAddress = "N/A",
            City = "N/A",
            StateProvince = "N/A",
            Country = "N/A",
            RegistrationStatus = RegistrationStatus.Approved,
            RegistrationSubmittedAt = DateTimeOffset.UtcNow,
            ProofOfAddressDocumentType = "N/A",
            ProofOfAddressFileName = "N/A",
            ProofOfAddressContentType = "application/pdf",
            ProofOfAddressContent = [0x25, 0x50, 0x44, 0x46],
        };

        var result = await userManager.CreateAsync(user, Password);
        if (!result.Succeeded)
            throw new InvalidOperationException(string.Join("; ", result.Errors.Select(e => e.Description)));

        await userManager.AddToRoleAsync(user, Roles.Admin);

        // A pre-existing, still-enabled credential from before Admin accounts became
        // WebAuthn-only - the whole point of this test is proving it's now inert.
        var userId = new UserId(user.Id);
        twoFactorCredentials.Add(new TwoFactorCredential(TwoFactorCredentialId.New(), userId, TotpSecret, DateTimeOffset.UtcNow));
        await unitOfWork.SaveChangesAsync(CancellationToken.None);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [CrossLedgerApiFactoryFact]
    public async Task VerifyLogin_rejects_a_correct_totp_code_for_an_admin_account_with_403_two_factor_method_not_allowed()
    {
        var loginResponse = await _client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(_email, Password));
        loginResponse.EnsureSuccessStatusCode();
        var challenge = await loginResponse.Content.ReadFromJsonAsync<LoginChallengeResponse>();
        challenge!.AvailableMethods.Should().BeEquivalentTo([TwoFactorMethods.WebAuthn]);

        var code = new Totp(Base32Encoding.ToBytes(TotpSecret)).ComputeTotp();
        var verifyResponse = await _client.PostAsJsonAsync(
            "/api/v1/auth/2fa/login/verify",
            new VerifyTwoFactorLoginRequest(challenge.ChallengeToken, TwoFactorMethods.Totp, code));

        verifyResponse.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var body = await verifyResponse.Content.ReadFromJsonAsync<Dictionary<string, object>>();
        body!["code"].ToString().Should().Be("TWO_FACTOR_METHOD_NOT_ALLOWED");
    }
}
