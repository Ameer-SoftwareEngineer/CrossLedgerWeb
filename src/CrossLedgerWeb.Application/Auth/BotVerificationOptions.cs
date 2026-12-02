namespace CrossLedgerWeb.Application.Auth;

/// <summary>Lives in Application, not Infrastructure, for the same reason CardIssuingOptions
/// does (see its own doc comment) - LoginCommandHandler and friends are all Application-layer
/// and need the Enabled flag directly; Infrastructure still binds this exact type via
/// services.Configure.</summary>
public sealed class BotVerificationOptions
{
    public const string SectionName = "BotVerification";

    /// <summary>Off by default - every existing test, CI run and dev setup keeps using
    /// DevNoOpBotVerificationService unless this is explicitly turned on with a real
    /// VerifyUrl/SecretKey from a CAPTCHA-style provider (Cloudflare Turnstile, reCAPTCHA -
    /// both return {"success": bool} from the same secret+response POST shape, so one
    /// generic HTTP implementation covers either without hardcoding a vendor).</summary>
    public bool Enabled { get; set; }

    public string VerifyUrl { get; set; } = string.Empty;

    public string SecretKey { get; set; } = string.Empty;
}
