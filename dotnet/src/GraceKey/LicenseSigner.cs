using System.Globalization;
using System.Security.Cryptography;
using Org.BouncyCastle.Math.EC.Rfc8032;

namespace GraceKey.Signing;

/// <summary>Your two keys.</summary>
public sealed class KeyPair
{
    internal KeyPair(string publicKey, string privateKey)
    {
        PublicKey = publicKey;
        PrivateKey = privateKey;
    }

    /// <summary>Safe to put in your app.</summary>
    public string PublicKey { get; }

    /// <summary>Secret. Anyone who has it can create licenses for your app.</summary>
    public string PrivateKey { get; }
}

/// <summary>The license you want to create.</summary>
public sealed class NewLicense
{
    private string? _device;

    /// <summary>Describes a license.</summary>
    /// <param name="app">Your app's name.</param>
    /// <param name="customer">Who it is for. Anyone can read this, so keep private details out.</param>
    /// <param name="type">A free trial or paid time.</param>
    /// <param name="endsOn">Last full day. Only the date is used.</param>
    public NewLicense(string app, string customer, LicenseType type, DateTime endsOn)
    {
        if (string.IsNullOrEmpty(app)) throw new ArgumentException("GraceKey: app is required", nameof(app));
        if (string.IsNullOrEmpty(customer)) throw new ArgumentException("GraceKey: customer is required", nameof(customer));
        if (type is not (LicenseType.Trial or LicenseType.Paid)) throw new ArgumentOutOfRangeException(nameof(type));
        if (!License.IsValidEnd(endsOn)) throw new ArgumentOutOfRangeException(nameof(endsOn), "GraceKey: endsOn must be a real date");

        App = app;
        Customer = customer;
        Type = type;
        EndsOn = endsOn.Date;
    }

    /// <summary>Your app's name.</summary>
    public string App { get; }

    /// <summary>Who it is for.</summary>
    public string Customer { get; }

    /// <summary>A free trial or paid time.</summary>
    public LicenseType Type { get; }

    /// <summary>Last full day.</summary>
    public DateTime EndsOn { get; }

    /// <summary>Set this to make the license work on one device only.</summary>
    public string? Device
    {
        get => _device;
        set => _device = value != ""
            ? value
            : throw new ArgumentException("GraceKey: Device must not be empty. Leave it out to allow any device", nameof(value));
    }
}

/// <summary>Creates keys and licenses. For your own computer or server. Never use it in the app you give to customers.</summary>
public static class LicenseSigner
{
    /// <summary>Creates your keys. Do this once per app.</summary>
    public static KeyPair CreateKeys()
    {
        var secret = new byte[Ed25519.SecretKeySize];
        using (var random = RandomNumberGenerator.Create()) random.GetBytes(secret);
        var privateKey = License.PrivatePrefix + TextCodec.ToBase64Url(secret);
        return new KeyPair(PublicKeyFrom(privateKey), privateKey);
    }

    /// <summary>Finds the public key that belongs to a private key.</summary>
    public static string PublicKeyFrom(string privateKey)
    {
        var publicKey = new byte[Ed25519.PublicKeySize];
        Ed25519.GeneratePublicKey(ReadPrivateKey(privateKey), 0, publicKey, 0);
        return License.PublicPrefix + TextCodec.ToBase64Url(publicKey);
    }

    /// <summary>Creates a signed license. The result is one line of text to send to your customer.</summary>
    /// <param name="license">The license you want.</param>
    /// <param name="privateKey">Your private key.</param>
    /// <param name="now">Current time. Only useful in tests.</param>
    public static string CreateLicense(NewLicense license, string privateKey, DateTimeOffset? now = null)
    {
        if (license is null) throw new ArgumentNullException(nameof(license));
        var key = ReadPrivateKey(privateKey);

        var header = TextCodec.WriteJson(writer =>
        {
            writer.WriteString("alg", "EdDSA");
            writer.WriteString("typ", "JWT");
        });
        var body = TextCodec.WriteJson(writer =>
        {
            writer.WriteString("app", license.App);
            writer.WriteString("customer", license.Customer);
            writer.WriteString("type", license.Type == LicenseType.Trial ? "trial" : "paid");
            writer.WriteString("endsOn", license.EndsOn.ToString(License.DateFormat, CultureInfo.InvariantCulture));
            writer.WriteNumber("issuedAt", (now ?? DateTimeOffset.UtcNow).ToUnixTimeSeconds());
            if (license.Device is not null) writer.WriteString("device", license.Device);
        });

        var text = $"{Part(header)}.{Part(body)}";
        var message = TextCodec.ToUtf8(text);
        var signature = new byte[Ed25519.SignatureSize];
        Ed25519.Sign(key, 0, message, 0, message.Length, signature, 0);
        return $"{text}.{TextCodec.ToBase64Url(signature)}";
    }

    private static string Part(string json) => TextCodec.ToBase64Url(TextCodec.ToUtf8(json));

    // The error never shows the key.
    private static byte[] ReadPrivateKey(string privateKey) =>
        TextCodec.ReadKey(privateKey, License.PrivatePrefix)
        ?? throw new ArgumentException($"GraceKey: privateKey must be a key that starts with \"{License.PrivatePrefix}\"", nameof(privateKey));
}
