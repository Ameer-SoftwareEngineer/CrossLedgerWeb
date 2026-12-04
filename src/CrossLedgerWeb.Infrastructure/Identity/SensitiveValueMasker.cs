using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace CrossLedgerWeb.Infrastructure.Identity;

/// <summary>DevLogSmsSender/DevLogEmailSender exist purely so a developer running this
/// locally can see what a real provider would have sent - but the raw 2FA code or
/// password-reset token inside that message has no business surviving in the clear in
/// whatever sink ILogger ends up writing to (a file, a log aggregator, a support export).
/// This isn't a general PII-redaction engine - it targets exactly the two shapes this
/// codebase's dev senders are ever handed: SendTwoFactorSmsCodeAsync's numeric SMS code
/// (IdentityService.cs), and RequestPasswordResetAsync's reset link, whose "token="
/// query value is the actual credential. Each is replaced with a short, stable
/// fingerprint - a developer can still tell "this is the same code as the last line"
/// without the value itself ever appearing.</summary>
public static partial class SensitiveValueMasker
{
    [GeneratedRegex(@"\d{4,}")]
    private static partial Regex NumericCodePattern();

    [GeneratedRegex(@"(?<=[?&]token=)[^&\s]+")]
    private static partial Regex TokenQueryParameterPattern();

    public static string Mask(string message)
    {
        var masked = TokenQueryParameterPattern().Replace(message, match => Fingerprint(match.Value));
        return NumericCodePattern().Replace(masked, match => Fingerprint(match.Value));
    }

    private static string Fingerprint(string value) =>
        $"[REDACTED:{Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)))[..8].ToLowerInvariant()}]";
}
