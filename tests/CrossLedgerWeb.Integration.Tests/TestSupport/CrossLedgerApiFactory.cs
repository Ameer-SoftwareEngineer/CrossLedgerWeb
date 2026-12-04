using CrossLedgerWeb.Application.Abstractions;
using CrossLedgerWeb.Application.Auth;
using CrossLedgerWeb.Domain.Auth;
using CrossLedgerWeb.Domain.ValueObjects;
using CrossLedgerWeb.Infrastructure.Identity;
using CrossLedgerWeb.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CrossLedgerWeb.Integration.Tests.TestSupport;

/// <summary>Boots the real Api host (Program's own startup: role seeding, every
/// middleware, every real handler) against a throwaway LocalDB database, rather than
/// swapping in SQLite - this codebase's Reporting readers (TransferLimitsReader,
/// LedgerEntryReader, ...) open their own raw SqlConnection straight off
/// ConnectionStrings:Default, bypassing EF Core entirely, so no EF-provider swap would
/// reach them. Overriding the connection string instead fixes both the EF side and the
/// raw-SqlConnection side in one move, and is also what makes a real RowVersion
/// concurrency conflict (IdorRegressionTests' sibling, TransferConcurrencyTests)
/// observable at all. Only constructed from behind CrossLedgerApiFactoryFact, which
/// skips everywhere LocalDB isn't reachable (CI included).
///
/// Implements xUnit's IAsyncLifetime itself (explicitly, so it doesn't collide with
/// WebApplicationFactory's own IAsyncDisposable.DisposeAsync) so it can be used as an
/// IClassFixture - one throwaway database, created and migrated once for the whole test
/// class rather than once per [Fact]. Migrating (schema + every stored procedure) is
/// expensive enough, and several of these classes run in the same process, that
/// per-test migration caused real SqlException timeouts from LocalDB under the
/// resulting contention - this is the fix, not a workaround.</summary>
public sealed class CrossLedgerApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly string _databaseName = $"CrossLedgerDatabase_Test_{Guid.NewGuid():N}";
    private string ConnectionString =>
        $"Server=(localdb)\\mssqllocaldb;Database={_databaseName};Trusted_Connection=True;TrustServerCertificate=True;";

    // 60s, well above the 30s default - LocalDB creating a brand-new database and
    // running every migration (schema plus every stored procedure) from cold can be
    // slow under the load of several such databases being provisioned around the same
    // time, which is exactly the scenario IClassFixture (one provision per class, not
    // per test) already cuts down as far as this suite reasonably can.
    private static DbContextOptions<CrossLedgerWebDbContext> BuildOptions(string connectionString) =>
        new DbContextOptionsBuilder<CrossLedgerWebDbContext>()
            .UseSqlServer(connectionString, o => o.CommandTimeout(60))
            .Options;

    async Task IAsyncLifetime.InitializeAsync()
    {
        await using var db = new CrossLedgerWebDbContext(BuildOptions(ConnectionString), TestDataProtection.Provider);
        await db.Database.MigrateAsync();
    }

    async Task IAsyncLifetime.DisposeAsync()
    {
        await using var db = new CrossLedgerWebDbContext(BuildOptions(ConnectionString), TestDataProtection.Provider);
        await db.Database.EnsureDeletedAsync();

        await base.DisposeAsync();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureAppConfiguration((_, config) =>
        {
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = ConnectionString,
                // AddJwtBearer reads this at startup from configuration, not from
                // appsettings.json's empty default (the real signing key lives in user
                // secrets on a dev machine) - any fixed, sufficiently long value works here.
                ["Jwt:SigningKey"] = "integration-test-signing-key-at-least-32-bytes-long-0123456789",
                ["Jwt:Issuer"] = "CrossLedgerWeb",
                ["Jwt:Audience"] = "CrossLedgerWeb",
                // High enough that a test issuing many requests against the same seeded
                // user never trips MoneyMovement's 20/min production default.
                ["RateLimits:MoneyMovementPermitLimit"] = "100000",
            });
        });
    }

    public HttpClient CreateApiClient() =>
        CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

    /// <summary>Seeds an approved, role-assigned customer directly through UserManager
    /// and mints real tokens through the same ILoginTokenIssuer a real login uses -
    /// deliberately skipping the registration/KYC-approval/2FA-enrollment ceremony
    /// (covered by its own handler tests elsewhere) so these tests can focus on what
    /// they're actually for: whether an authenticated customer's token can reach another
    /// customer's resources. The resulting access token is otherwise completely real and
    /// goes through the same JwtBearer validation as any other request.</summary>
    public async Task<(UserId UserId, string AccessToken)> CreateApprovedCustomerAsync(string email)
    {
        using var scope = Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var tokenIssuer = scope.ServiceProvider.GetRequiredService<ILoginTokenIssuer>();

        var user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            EmailConfirmed = true,
            PhoneNumber = "+10000000000",
            PhoneNumberConfirmed = true,
            FirstName = "Test",
            LastName = "Customer",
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

        var result = await userManager.CreateAsync(user, "Test@12345");
        if (!result.Succeeded)
            throw new InvalidOperationException(string.Join("; ", result.Errors.Select(e => e.Description)));

        await userManager.AddToRoleAsync(user, Roles.Customer);

        var userId = new UserId(user.Id);
        var tokens = tokenIssuer.IssueTokens(userId, email, [Roles.Customer]);
        return (userId, tokens.AccessToken);
    }
}
