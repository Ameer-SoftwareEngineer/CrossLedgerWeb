using CrossLedgerWeb.Application.Abstractions;
using CrossLedgerWeb.Application.Auth;
using CrossLedgerWeb.Application.Cards;
using CrossLedgerWeb.Application.Fraud;
using CrossLedgerWeb.Application.Limits;
using CrossLedgerWeb.Application.Payments;
using CrossLedgerWeb.Infrastructure.Cards;
using CrossLedgerWeb.Infrastructure.Fraud;
using CrossLedgerWeb.Infrastructure.Fx;
using CrossLedgerWeb.Infrastructure.Identity;
using CrossLedgerWeb.Infrastructure.Ledger;
using CrossLedgerWeb.Infrastructure.Persistence;
using CrossLedgerWeb.Infrastructure.Reporting;
using CrossLedgerWeb.Infrastructure.Repositories;
using CrossLedgerWeb.Infrastructure.Webhooks;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace CrossLedgerWeb.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddDbContext<CrossLedgerWebDbContext>(options =>
            options.UseSqlServer(configuration.GetConnectionString("Default")));

        services.AddScoped<IWalletRepository, WalletRepository>();
        services.AddScoped<IQuoteRepository, QuoteRepository>();
        services.AddScoped<IOtcRequestRepository, OtcRequestRepository>();
        services.AddScoped<ICardRepository, CardRepository>();
        services.AddScoped<ICardPurchaseRepository, CardPurchaseRepository>();
        services.AddScoped<ICardAuthorizationRepository, CardAuthorizationRepository>();
        services.AddScoped<IMerchantSettlementWalletResolver, MerchantSettlementWalletResolver>();
        services.AddScoped<ICardNumberGenerator, CardNumberGenerator>();
        services.Configure<CardIssuingOptions>(configuration.GetSection(CardIssuingOptions.SectionName));
        services.AddScoped<SimulatedCardIssuer>();
        services.AddScoped<StripeCardIssuer>();
        services.AddScoped<ICardIssuer>(sp => sp.GetRequiredService<IOptions<CardIssuingOptions>>().Value.UseStripe
            ? sp.GetRequiredService<StripeCardIssuer>()
            : sp.GetRequiredService<SimulatedCardIssuer>());
        services.AddScoped<IFxSettlementWalletResolver, FxSettlementWalletResolver>();
        services.AddScoped<IPayoutReserveWalletResolver, PayoutReserveWalletResolver>();
        services.AddScoped<IPayoutRepository, PayoutRepository>();
        services.AddScoped<IProcessedWebhookEventStore, ProcessedWebhookEventStore>();
        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<IIdempotencyStore, IdempotencyStore>();
        services.AddScoped<IRoutingAuditLog, RoutingAuditLog>();
        services.AddScoped<IProviderStatsProvider, ProviderStatsReader>();
        services.AddScoped<ITransactionHistoryReader, TransactionHistoryReader>();
        services.AddScoped<ILedgerEntryReader, LedgerEntryReader>();
        services.AddScoped<IFxRateOhlcReader, FxRateOhlcReader>();
        services.AddScoped<IAccountStatementReader, AccountStatementReader>();
        services.AddScoped<ILedgerReconciliationReader, LedgerReconciliationReader>();
        services.AddScoped<ITransferLimitsReader, TransferLimitsReader>();
        services.AddScoped<IWalletBalanceReader, WalletBalanceReader>();
        services.AddScoped<IManualTransferPoster, ManualTransferPoster>();
        services.AddScoped<ICardAuthorizationHoldReservation, CardAuthorizationHoldReservation>();
        services.AddSingleton<IClock, SystemClock>();
        services.Configure<TransactionLimitsOptions>(configuration.GetSection(TransactionLimitsOptions.SectionName));

        services.Configure<WebhookOptions>(configuration.GetSection(WebhookOptions.SectionName));

        // AllowAutoRedirect: false - the SSRF guard in WebhookDestinationValidator
        // checks the configured SubscriberUrl itself, but a redirect response from that
        // (validated) destination could still point anywhere; without this the default
        // HttpClientHandler would follow it there without ever re-validating.
        services.AddHttpClient<IWebhookNotifier, WebhookNotifier>()
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });

        services.Configure<FraudDetectionOptions>(configuration.GetSection(FraudDetectionOptions.SectionName));
        services.AddScoped<IFraudFlagRepository, FraudFlagRepository>();
        services.AddScoped<IFraudDetector, ImpossibleTravelDetector>();
        services.AddScoped<IFraudDetector, VelocitySpikeDetector>();
        services.AddScoped<IFraudDetector, CredentialStuffingDetector>();
        services.AddScoped<IFraudDetector, AdminAnomalyDetector>();
        services.AddHttpClient<IGeoIpLookupService, IpApiGeoIpLookupService>(client =>
        {
            client.BaseAddress = new Uri("http://ip-api.com/");
            client.Timeout = TimeSpan.FromSeconds(3);
        });

        // CrossLedgerWebDbContext needs IDataProtectionProvider to encrypt TOTP secrets at
        // rest (specification 6.4). Locally this persists keys to the file system; in
        // production it would be configured with PersistKeysToAzureKeyVault.
        services.AddDataProtection();

        AddExchangeRateProviders(services, configuration);
        AddIdentityAndJwt(services, configuration);

        return services;
    }

    private static void AddIdentityAndJwt(IServiceCollection services, IConfiguration configuration)
    {
        services
            .AddIdentityCore<ApplicationUser>(options =>
            {
                // Argon2PasswordHasher below replaces Identity's default PBKDF2 hasher;
                // these options are the account-policy side of specification 6.1.
                options.Password.RequiredLength = 8;
                options.Password.RequireNonAlphanumeric = true;
                options.Password.RequireUppercase = true;
                options.Password.RequireLowercase = true;
                options.Password.RequireDigit = true;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
                options.User.RequireUniqueEmail = true;
            })
            .AddRoles<ApplicationRole>()
            .AddEntityFrameworkStores<CrossLedgerWebDbContext>()
            .AddSignInManager()
            .AddDefaultTokenProviders();

        services.AddScoped<IPasswordHasher<ApplicationUser>, Argon2PasswordHasher>();

        services.Configure<JwtOptions>(configuration.GetSection(JwtOptions.SectionName));
        services.AddScoped<IJwtTokenGenerator, JwtTokenGenerator>();
        services.AddScoped<IStepUpTokenValidator, StepUpTokenValidator>();
        services.AddScoped<ITwoFactorChallengeTokenValidator, TwoFactorChallengeTokenValidator>();
        services.AddScoped<IIdentityService, IdentityService>();
        services.AddScoped<IUserAdminService, UserAdminService>();
        services.AddScoped<IRefreshTokenRepository, RefreshTokenRepository>();
        services.AddScoped<ITrustedDeviceRepository, TrustedDeviceRepository>();

        services.AddScoped<ITotpProvider, TotpProvider>();
        services.AddScoped<ITwoFactorCredentialRepository, TwoFactorCredentialRepository>();
        services.AddScoped<IRecoveryCodeRepository, RecoveryCodeRepository>();
        services.AddScoped<IUsedTotpCodeRepository, UsedTotpCodeRepository>();
        services.AddScoped<ISecurityAuditLogRepository, SecurityAuditLogRepository>();
        services.AddScoped<ISmsSender, DevLogSmsSender>();
        services.AddScoped<IEmailSender, DevLogEmailSender>();

        // Admin-only phishing-resistant 2FA (also optional for everyone else) -
        // ServerDomain/Origins come from config so dev vs. production can point at
        // different frontend origins without a code change.
        services.AddFido2(configuration.GetSection("Fido2"));
        services.AddScoped<IWebAuthnService, WebAuthnService>();
        services.AddScoped<IWebAuthnCredentialRepository, WebAuthnCredentialRepository>();
        services.AddScoped<IWebAuthnCeremonyTokenValidator, WebAuthnCeremonyTokenValidator>();

        services.Configure<BotVerificationOptions>(configuration.GetSection(BotVerificationOptions.SectionName));
        services.AddScoped<DevNoOpBotVerificationService>();
        services.AddHttpClient<HttpBotVerificationService>();
        services.AddScoped<IBotVerificationService>(sp => sp.GetRequiredService<IOptions<BotVerificationOptions>>().Value.Enabled
            ? sp.GetRequiredService<HttpBotVerificationService>()
            : sp.GetRequiredService<DevNoOpBotVerificationService>());
    }

    private static void AddExchangeRateProviders(IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<ExchangeRateApiOptions>(configuration.GetSection(ExchangeRateApiOptions.SectionName));

        services.AddHttpClient<ExchangeRateApiProvider>(client =>
        {
            client.BaseAddress = new Uri("https://v6.exchangerate-api.com/");
        });

        services.AddHttpClient<FrankfurterProvider>(client =>
        {
            // frankfurter.app now redirects here permanently; pointing at the current
            // domain directly avoids paying for that redirect on every call. Frankfurter
            // is ECB-sourced, so it only covers the ~30 currencies the ECB publishes -
            // PKR is notably not one of them, so it cannot actually fall back for the
            // USD -> PKR corridor the specification uses as its own example. It still
            // covers the major/EU corridors it was chosen for.
            client.BaseAddress = new Uri("https://api.frankfurter.dev/v1/");
        });

        services.AddMemoryCache();

        // Composition order: Caching(Resilient(Primary, Fallback)) - a singleton so the
        // circuit breaker inside ResilientExchangeRateProvider actually accumulates
        // state across requests instead of resetting every call.
        services.AddSingleton<IExchangeRateProvider>(sp =>
        {
            var primary = sp.GetRequiredService<ExchangeRateApiProvider>();
            var fallback = sp.GetRequiredService<FrankfurterProvider>();
            var resilient = new ResilientExchangeRateProvider(primary, fallback);
            var cache = sp.GetRequiredService<IMemoryCache>();
            return new CachingExchangeRateProvider(resilient, cache);
        });
    }
}
