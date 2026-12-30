using System.Globalization;
using System.Text.Json;

namespace GraceKey;

/// <summary>What the customer has.</summary>
public enum LicenseType
{
    /// <summary>A free trial. It never gets extra days.</summary>
    Trial,

    /// <summary>Paid time. It gets extra days at the end.</summary>
    Paid,
}

/// <summary>What is inside a signed license. Anyone can read it, but only the private key can create it.</summary>
public sealed class License
{
    internal const string PublicPrefix = "gk_public_";
    internal const string PrivatePrefix = "gk_private_";
    internal const string DateFormat = "yyyy-MM-dd";

    private License(string app, string customer, LicenseType type, DateTime endsOn, double issuedAt, string? device)
    {
        App = app;
        Customer = customer;
        Type = type;
        EndsOn = endsOn;
        IssuedAt = issuedAt;
        Device = device;
    }

    /// <summary>Your app's name. A license for one app is refused by another.</summary>
    public string App { get; }

    /// <summary>Who it is for: a name or your own customer number.</summary>
    public string Customer { get; }

    /// <summary>A free trial or paid time.</summary>
    public LicenseType Type { get; }

    /// <summary>Last full day of the trial or paid time. Only the date is used.</summary>
    public DateTime EndsOn { get; }

    /// <summary>When the license was created, in seconds since 1970.</summary>
    public double IssuedAt { get; }

    /// <summary>If set, the license only works on this device.</summary>
    public string? Device { get; }

    // The JavaScript version refuses years before 100, so this one does too.
    internal static bool IsValidEnd(DateTime date) => date.Year >= 100;

    internal static License? Parse(JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.Object) return null;
        if (TextCodec.JsonText(value, "app") is not { } app) return null;
        if (TextCodec.JsonText(value, "customer") is not { } customer) return null;

        LicenseType type;
        switch (TextCodec.JsonText(value, "type"))
        {
            case "trial": type = LicenseType.Trial; break;
            case "paid": type = LicenseType.Paid; break;
            default: return null;
        }

        var date = TextCodec.JsonText(value, "endsOn");
        if (!DateTime.TryParseExact(date, DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var endsOn)) return null;
        if (!IsValidEnd(endsOn)) return null;
        if (TextCodec.JsonNumber(value, "issuedAt") is not { } issuedAt) return null;

        // A device that is present but malformed must be refused, not treated as "any device".
        string? device = null;
        if (value.TryGetProperty("device", out _))
        {
            device = TextCodec.JsonText(value, "device");
            if (string.IsNullOrEmpty(device)) return null;
        }

        return new License(app, customer, type, endsOn, issuedAt, device);
    }
}
