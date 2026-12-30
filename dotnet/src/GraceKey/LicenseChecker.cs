using System.Text.Json;
using Org.BouncyCastle.Math.EC.Rfc8032;

namespace GraceKey;

/// <summary>Checks a license without saving anything. Most apps should use <see cref="GraceKeyClient"/>.</summary>
public static class LicenseChecker
{
    private const double DayMs = 86_400_000;

    /// <summary>Checks a license. Needs no internet. A bad license returns a result and never throws.</summary>
    /// <param name="text">The license text.</param>
    /// <param name="options">Your app's settings.</param>
    /// <param name="lastSeen">The latest time this app has seen. Used to notice a clock moved back.</param>
    /// <param name="now">Current time. Only useful in tests.</param>
    public static CheckResult Check(string? text, GraceKeyOptions options, DateTimeOffset? lastSeen = null, DateTimeOffset? now = null)
    {
        if (options is null) throw new ArgumentNullException(nameof(options));
        return Check(text, options, lastSeen?.ToUnixTimeMilliseconds() ?? 0, now ?? DateTimeOffset.Now);
    }

    internal static CheckResult Check(string? text, GraceKeyOptions options, double lastSeenMs, DateTimeOffset now)
    {
        var compact = TextCodec.RemoveSpaces(text);
        if (compact.Length == 0) return new CheckResult(InvalidReason.Missing);

        var parts = compact.Split('.');
        if (parts.Length != 3) return new CheckResult(InvalidReason.Malformed);

        License? license;
        byte[] signature;
        try
        {
            using var header = ReadJson(parts[0]);
            if (header.RootElement.ValueKind != JsonValueKind.Object || TextCodec.JsonText(header.RootElement, "alg") != "EdDSA")
            {
                return new CheckResult(InvalidReason.Malformed);
            }

            signature = TextCodec.FromBase64Url(parts[2]);
            using var body = ReadJson(parts[1]);
            license = License.Parse(body.RootElement);
        }
        catch (Exception e) when (e is FormatException or ArgumentException or JsonException or InvalidOperationException)
        {
            return new CheckResult(InvalidReason.Malformed);
        }

        var message = TextCodec.ToUtf8($"{parts[0]}.{parts[1]}");
        var genuine = signature.Length == Ed25519.SignatureSize
            && Array.Exists(options.Keys, key => Ed25519.Verify(signature, 0, key, 0, message, 0, message.Length));
        if (!genuine) return new CheckResult(InvalidReason.BadSignature);
        if (license is null) return new CheckResult(InvalidReason.Malformed);
        if (license.App != options.App) return new CheckResult(InvalidReason.WrongApp);
        if (license.Device is not null && license.Device != options.Device) return new CheckResult(InvalidReason.WrongDevice);

        // One day of tolerance covers time zones and small clock errors.
        var latestKnown = Math.Max(license.IssuedAt * 1000, lastSeenMs);
        if (now.ToUnixTimeMilliseconds() < latestKnown - DayMs) return new CheckResult(LicenseStatus.ClockChanged, license);

        // Days follow the device's own time zone.
        var daysLeft = (license.EndsOn - now.ToLocalTime().Date).Days;
        if (daysLeft >= 0) return new CheckResult(LicenseStatus.Active, license, daysLeft);

        var extraLeft = daysLeft + (license.Type == LicenseType.Paid ? options.GraceDays : 0);
        return extraLeft >= 0
            ? new CheckResult(LicenseStatus.Grace, license, extraLeft)
            : new CheckResult(LicenseStatus.Ended, license);
    }

    private static JsonDocument ReadJson(string part) => JsonDocument.Parse(TextCodec.FromUtf8(TextCodec.FromBase64Url(part)));
}
