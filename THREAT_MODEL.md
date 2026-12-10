# CrossLedger Threat Model

Last reviewed: 2026-12-09, alongside closing the admin WebAuthn/FIDO2 2FA gap, a clean OWASP ZAP dynamic scan of the dev API, the end-to-end IDOR regression suite, and adding send-to-another-customer transfers. This document is maintained alongside the code, not written once and forgotten — update it whenever a new actor, asset, or control is added.

## Scope

CrossLedger is a multi-currency ledger, payments, and prepaid card-issuing platform: a .NET 8 API (`CrossLedgerWeb`) and a Blazor WebAssembly frontend, backed by SQL Server, integrated with Stripe Issuing for card issuance/authorization and with FX-rate/payout providers. This document covers the system as deployed from this repository — it does not cover the security of Stripe, the FX/payout providers, or Azure itself, only how CrossLedger uses them.

## Actors

| Actor | Capability | Trust level |
|---|---|---|
| **Customer** | Owns wallets/cards, authenticated via password + mandatory 2FA | Authenticated, scoped to their own resources only |
| **Admin** | Full read access to all customers' operational data, manual transfers, fraud-flag resolution, card/webhook review | Authenticated, highest internal trust — also the highest-value target |
| **Outside attacker (unauthenticated)** | No account; attacks the public surface directly | Untrusted |
| **Malicious/compromised customer** | A real, authenticated account used to attack other customers or the platform itself | Authenticated, but adversarial |
| **Compromised third-party provider** | Stripe Issuing, the FX/payout providers, or the outbound webhook subscriber, if any of their infrastructure or credentials is compromised | External, only trusted within narrow, verified channels |
| **Compromised CI/supply chain** | A malicious NuGet package, a compromised GitHub Action, or a leaked repo secret | External, trusted implicitly unless specifically guarded against |

## Assets, ranked by what losing them costs

1. **Wallet balances / the ledger itself** — the thing the whole system exists to protect. Loss mode: unauthorized debit, double-spend, balance corruption.
2. **Customer PII and KYC documents** — identity details, proof of address, phone numbers.
3. **Card data** — PAN, CVV, PIN (even encrypted, a decryption-key compromise is catastrophic).
4. **Admin access** — a compromised admin account/token can read everyone's data and move money via the manual-transfer tool.
5. **Signing/encryption secrets** — JWT signing key, webhook HMAC secret, card-PIN encryption key, Stripe API/webhook keys.
6. **Availability** — the ledger reconciliation job, card-authorization webhook path, and login path all need to keep working; an outage during a card authorization is a declined real-world purchase.

## Threats and the controls that answer them

### Customer → another customer's assets (IDOR / lateral movement)

**Threat:** An authenticated customer tries to read or act on another customer's wallet, card, OTC trade, or transaction history just by guessing/enumerating an id.

**Controls:**
- Every customer-facing by-id endpoint (wallets, transfers, payouts, cards, OTC) checks the resource's owner against the caller's id from the JWT before acting — fixed platform-wide in commit `45c7912` after an earlier audit found a bypass. See `CreateTransferCommandHandler.cs`, `GetWalletBalanceQueryHandler.cs`, every handler under `src/CrossLedgerWeb.Application/Cards/`.
- Ownership failures return `404`, never `403` — this is deliberate: confirming a resource *exists* but isn't yours is itself a leak (`DomainExceptionHandler.cs`).
- **Closed:** `tests/CrossLedgerWeb.Integration.Tests/Security/IdorRegressionTests.cs` proves this end-to-end against the real HTTP pipeline (real `JwtBearer` auth, real controllers/handlers, a real LocalDB-backed database) — a second customer's real access token gets a real 404 from wallet balance/transactions/statement, a transfer's ledger entries, and OTC-request rejection. Cards and OTC-create are deliberately not covered by this suite (disproportionate setup cost — see the file's own doc comment for why); cards' ownership checks are instead independently verified at the code level, one handler at a time.

### Customer → another customer, by consent (send-to-another-customer transfers)

**Threat:** `CreateTransferCommandHandler` deliberately never ownership-checks the *target* wallet — it's the recipient's wallet, shared like an account number, which is how a transfer legitimately reaches someone else. Letting the frontend's Send Money flow actually address another customer (instead of only ever resolving to the caller's own wallet) requires a way to turn "an email" into "a wallet id," which is itself a narrow, intentional exception to the "never confirm whether an account exists" rule every other endpoint in this document follows (e.g. `forgot-password` always returns `204` regardless of whether the email matches an account).

**Controls:**
- `GET /api/v1/transfers/resolve-recipient` (`ResolveTransferRecipientQueryHandler.cs`) only ever reveals a truncated first-name + last-initial (e.g. "Jane D.") — never the full name, email, or anything else — and only for an `Approved`, `Customer`-role account that holds a wallet in the requested currency.
- The same `404 RECIPIENT_NOT_FOUND` is returned whether the email doesn't match any account, the account isn't an approved customer, or it simply has no wallet in that currency — no distinguishing signal either way (see `IdentityService.FindTransferRecipientAsync`).
- The endpoint sits under `TransfersController`'s class-level `MoneyMovement` rate limit (20/min per authenticated caller) — this doubles as an anti-enumeration throttle here, not just an abuse guard like it is on every other endpoint in that controller.
- Accepted residual risk: a malicious *authenticated* customer could still use this, slowly, to probe whether a specific email is a CrossLedger customer with a given currency wallet — a minor information leak, traded for the ability to show the sender who they're about to pay before they commit to it. This is the same trade every real P2P payment app (Venmo, Wise, Cash App) makes.
- `tests/CrossLedgerWeb.Integration.Tests/Security/SendToAnotherCustomerTests.cs` proves the full loop end-to-end against the real HTTP pipeline: one real customer resolves a second real customer by email, pays their resolved wallet, and the recipient's real balance moves.

### Outside attacker → authentication surface

**Threat:** Credential stuffing, brute-forcing a password, brute-forcing a TOTP code, replaying a captured 2FA code, or replaying a stolen refresh token.

**Controls:**
- Password lockout after 5 failed attempts, 15-minute cooldown (ASP.NET Identity, `DependencyInjection.cs`).
- Login and 2FA-verification endpoints are rate-limited per IP/subject (`RateLimiterPolicies.cs`, `Program.cs`).
- A successfully-used TOTP code cannot be replayed within its validity window (`UsedTotpCodeRepository`).
- Refresh tokens rotate on every use; presenting an already-rotated (stale) token revokes the **entire token family**, not just that one request — the strongest available signal that a token has leaked (`RefreshTokenRotation.cs`).
- Mandatory 2FA on every login (TOTP or SMS), plus step-up re-authentication for sensitive actions.
- An autonomous fraud-monitoring agent independently screens for impossible-travel logins, velocity spikes, and credential-stuffing patterns, and can auto-freeze the affected wallet (`src/CrossLedgerWeb.Application/Fraud/`).
- A provider-agnostic bot-verification (CAPTCHA) gate exists on login/register/password-reset/SMS-send, shipped disabled until a real provider key is configured, and fails closed if ever enabled (`IBotVerificationService`).

### Outside attacker → the platform's outbound integrations (SSRF)

**Threat:** The outbound payout-webhook sender is pointed at an internal or cloud-metadata address instead of the real subscriber, turning a notification feature into a way to read internal network state or steal a cloud credential.

**Controls:**
- The outbound webhook destination is validated before every send: the resolved IP must not be loopback/private/link-local, the scheme must be `https`, and redirects are not followed (`WebhookNotifier.cs`).
- Outbound webhook payloads are HMAC-signed (`X-CrossLedger-Signature`) so a receiver can verify authenticity.

### Compromised third-party provider → the platform

**Threat:** Someone who knows (or guesses) the Stripe webhook URL posts a forged card-authorization event to move money or approve a purchase that never happened.

**Controls:**
- Every inbound provider webhook (Stripe Issuing authorization/events, payout webhooks) verifies the sender's signature **before** the body is deserialized (`StripeSignatureVerifier.cs`, checked in `IssuingWebhooksController.cs` and `PaymentWebhooksController.cs`).
- Card-authorization and capture handlers dedup on the provider's own authorization/transaction id, so a replayed webhook is processed once (`DecideCardAuthorizationCommandHandler.cs`, `CaptureCardAuthorizationCommandHandler.cs`).
- A time-of-check/time-of-use race in card-authorization capture was found and closed; over-capture cases are routed to manual admin review rather than auto-approved.

### Malicious customer → the ledger itself

**Threat:** Double-spending, negative-amount transfers, exploiting rounding, or redeeming a locked FX quote more than once.

**Controls:**
- Every debit/credit passes through the single `Wallet.Post()` method, which holds the balance check, optimistic-concurrency (`RowVersion`), and frozen-wallet check in one place — never re-implemented per call site.
- `usp_PostTransfer` additionally takes `UPDLOCK, ROWLOCK` at the database level.
- Negative and zero amounts are rejected by FluentValidation on every money-moving command; `decimal` is used end-to-end, never `double`.
- FX quotes expire 30 seconds after issue, enforced server-side in the domain (`Quote.Convert` → `QuoteExpiredException`), not just hidden client-side.
- Rounding uses `MidpointRounding.ToEven` consistently, and the ledger's zero-sum invariant is enforced by construction (the same rounded `Money` value is posted on both legs of a conversion, not two independently-rounded values hoped to match).

### Admin account compromise

**Threat:** The single highest-value account in the system — full read access to every customer plus the manual-transfer tool.

**Controls:**
- Every admin action is audit-logged (`SecurityAuditEvent`, extended with admin-specific event types).
- The fraud-monitoring agent includes an admin-anomaly detector that screens admin actions themselves for unusual patterns.
- The Admin Console is entirely `[Authorize(Roles = Roles.Admin)]`-gated and additionally rate-limited as a class (`AdminController.cs`), bounding how fast an already-authenticated admin token can be used even if it's stolen.
- **Closed:** admin-role accounts (`profile.Roles.Contains(Roles.Admin)` — a dual-role account is governed by this for its whole login) are now required to use WebAuthn/FIDO2 at login; TOTP, SMS, recovery codes and the "remember this device" trusted-device grant are never offered or accepted for them, even if a legacy TOTP credential predates this change (`VerifyTwoFactorLoginCommandHandler` throws `TwoFactorMethodNotAllowedException` for any non-WebAuthn method on an admin login). An admin with no registered credential is forced to enroll one during the login ceremony itself, before any session exists — no recovery codes are issued for this enrollment, since a recovery code would itself be a phishable fallback that undermines the reason WebAuthn is required. The existing step-up re-authentication mechanism (`POST /api/v1/2fa/step-up`, gating actions like disabling 2FA) now additively accepts a WebAuthn assertion alongside the existing TOTP code, so an admin who never enrolls TOTP isn't left with an unreachable step-up dead end. Non-admin customers may also voluntarily register WebAuthn as an additional optional factor alongside TOTP/SMS.
- **New residual risk:** there's no break-glass recovery workflow if an admin loses every registered credential — mitigated by supporting multiple credentials per account (register a backup key via Security settings) but not eliminated. Building a full admin-recovery process (e.g. a second-admin-approved reset) is out of scope for this round and worth revisiting once there's a real admin headcount.

### Compromised CI/supply chain

**Threat:** A vulnerable transitive dependency, or a secret accidentally committed to the repo.

**Controls:**
- CI fails the build on any known-vulnerable NuGet package (`dotnet list package --vulnerable`), both repos; this already caught and fixed four real pre-existing vulnerable dependencies.
- Dependabot is enabled for dependency updates and security updates on both repositories.
- CodeQL static analysis runs on every PR and weekly on a schedule, both repos.
- GitHub secret scanning and push protection are enabled on both repositories (public repos, so this is free).
- The repos' full git history has been scanned with `gitleaks` — clean as of this review.

## Explicitly out of scope / accepted residual risk

- **No independent penetration test has been performed.** Everything above is reasoning about the code and automated scanning, not an external attacker's attempt.
- **Email and SMS delivery are development-log stubs**, not real providers — 2FA SMS codes and password-reset tokens are masked before being written to the dev log, but no real message is ever sent until a real provider is configured.
- **The system has never been deployed.** `infra/main.bicep` is authored and syntax-validated (Managed Identity, Key Vault, TLS 1.2 minimums, an admin IP allow-list, Defender for Cloud, resource locks, a Front Door WAF, baseline alerting) but intentionally never run against a real Azure subscription — that's the maintainer's deliberate decision, made to avoid cloud spend/exposure before the project is ready, not an oversight.
- **A dynamic scan has been run against the dev API, but not the frontend or a production-like environment.** An OWASP ZAP 2.17.1 active+passive baseline scan (spider + full active-scan policy: SQLi, XSS, path traversal, RCE, SSRF-adjacent probes, etc.) was run on 2026-12-07 against the local dev API (`http://localhost:5011`) using real dev-seeded customer and admin JWTs, covering all 68 OpenAPI-documented paths — result: 0 High/Medium/Low findings across ~40,800 requests (386 informational-only alerts). This is a point-in-time result on a snapshot of the app, not an ongoing guarantee, and it never touched the Blazor frontend directly or a deployed/production-configured instance.
