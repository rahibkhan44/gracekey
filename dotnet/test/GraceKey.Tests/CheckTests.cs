using System.Globalization;
using System.Text.Json;
using GraceKey.Signing;
using Org.BouncyCastle.Math.EC.Rfc8032;
using Xunit;

namespace GraceKey.Tests;

public class CheckTests
{
    private static readonly JsonElement Vectors =
        JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "vectors.json"))).RootElement;

    private static readonly KeyPair Keys = LicenseSigner.CreateKeys();
    private static readonly DateTimeOffset Now = new(new DateTime(2027, 1, 5, 12, 0, 0, DateTimeKind.Local));
    private static readonly GraceKeyOptions Options = new("demo", Keys.PublicKey);
    private static readonly string Good = Make(Keys);

    private static string Make(KeyPair keys) =>
        LicenseSigner.CreateLicense(new NewLicense("demo", "A", LicenseType.Paid, new DateTime(2027, 1, 31)), keys.PrivateKey, Now);

    public static TheoryData<string> CaseNames()
    {
        var names = new TheoryData<string>();
        foreach (var item in Vectors.GetProperty("cases").EnumerateArray()) names.Add(item.GetProperty("name").GetString()!);
        return names;
    }

    [Theory]
    [MemberData(nameof(CaseNames))]
    public void Shared_case(string name)
    {
        var item = Vectors.GetProperty("cases").EnumerateArray().Single(c => c.GetProperty("name").GetString() == name);
        var given = item.GetProperty("options");
        var options = new GraceKeyOptions(Vectors.GetProperty("app").GetString()!, Vectors.GetProperty("publicKey").GetString()!);
        if (given.TryGetProperty("device", out var device)) options.Device = device.GetString();
        if (given.TryGetProperty("graceDays", out var days)) options.GraceDays = days.GetInt32();
        DateTimeOffset? lastSeen = given.TryGetProperty("lastSeen", out var seen)
            ? DateTimeOffset.FromUnixTimeMilliseconds(seen.GetInt64())
            : null;
        var now = new DateTimeOffset(DateTime.Parse(given.GetProperty("now").GetString()!, CultureInfo.InvariantCulture));

        var result = LicenseChecker.Check(item.GetProperty("license").GetString(), options, lastSeen, now);

        var expected = item.GetProperty("expected");
        Assert.Equal(expected.GetProperty("status").GetString(), SnakeCase(result.Status.ToString()));
        Assert.Equal(result.Status is LicenseStatus.Active or LicenseStatus.Grace, result.CanEdit);
        if (expected.TryGetProperty("daysLeft", out var left)) Assert.Equal(left.GetInt32(), result.DaysLeft);
        if (expected.TryGetProperty("reason", out var reason)) Assert.Equal(reason.GetString(), SnakeCase(result.Reason.ToString()));
    }

    private static string SnakeCase(string name) =>
        string.Concat(name.Select((c, i) => i > 0 && char.IsUpper(c) ? "_" + c : c.ToString())).ToLowerInvariant();

    [Fact]
    public void Creates_a_license_with_the_same_content_as_the_JavaScript_version()
    {
        var theirs = Vectors.GetProperty("cases")[0].GetProperty("license").GetString()!;
        var privateKey = "gk_private_" + TextCodec.ToBase64Url(Enumerable.Repeat((byte)7, 32).ToArray());
        var publicKey = LicenseSigner.PublicKeyFrom(privateKey);
        Assert.Equal(Vectors.GetProperty("publicKey").GetString(), publicKey);

        var input = new NewLicense("demo", "Café ہاسٹل 🏠", LicenseType.Paid, new DateTime(2027, 1, 31));
        var ours = LicenseSigner.CreateLicense(input, privateKey, new DateTimeOffset(2027, 1, 1, 12, 0, 0, TimeSpan.Zero));

        Assert.Equal(Content(theirs), Content(ours));
        Assert.Equal("Café ہاسٹل 🏠", LicenseChecker.Check(ours, new GraceKeyOptions("demo", publicKey)).License!.Customer);
    }

    private static string Content(string license)
    {
        using var body = JsonDocument.Parse(TextCodec.FromBase64Url(license.Split('.')[1]));
        return string.Join("\n", body.RootElement.EnumerateObject().Select(p => $"{p.Name}={p.Value}"));
    }

    [Fact]
    public void Changing_any_single_character_is_refused()
    {
        for (var i = 0; i < Good.Length; i++)
        {
            var other = Good[i] == 'A' ? 'B' : 'A';
            var result = LicenseChecker.Check(Good.Substring(0, i) + other + Good.Substring(i + 1), Options, now: Now);
            // The last character of base64url can carry unused bits. The content is still the same then.
            if (i == Good.Length - 1 && result.Status == LicenseStatus.Active) continue;
            Assert.True(result.Status == LicenseStatus.Invalid, $"position {i}");
        }
    }

    [Theory]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("5")]
    [InlineData("{}")]
    [InlineData("""{"app":"demo","customer":"A","type":"free","endsOn":"2027-01-31","issuedAt":1}""")]
    [InlineData("""{"app":"demo","customer":"A","type":"Paid","endsOn":"2027-01-31","issuedAt":1}""")]
    [InlineData("""{"app":"demo","customer":"A","type":"paid","endsOn":"2027-02-31","issuedAt":1}""")]
    [InlineData("""{"app":"demo","customer":"A","type":"paid","endsOn":"never","issuedAt":1}""")]
    [InlineData("""{"app":"demo","customer":"A","type":"paid","endsOn":"2027-1-31","issuedAt":1}""")]
    [InlineData("""{"app":"demo","customer":"A","type":"paid","endsOn":" 2027-01-31","issuedAt":1}""")]
    [InlineData("""{"app":"demo","customer":"A","type":"paid","endsOn":"2027-01-31\n","issuedAt":1}""")]
    [InlineData("""{"app":"demo","customer":"A","type":"paid","endsOn":"0050-01-31","issuedAt":1}""")]
    [InlineData("""{"app":"demo","customer":"A","type":"paid","endsOn":"2027-01-31","issuedAt":"x"}""")]
    [InlineData("""{"app":"demo","customer":"A","type":"paid","endsOn":"2027-01-31","issuedAt":1e999}""")]
    [InlineData("""{"app":"demo","customer":"A","type":"paid","endsOn":"2027-01-31","issuedAt":1,"device":5}""")]
    [InlineData("""{"app":"demo","customer":"A","type":"paid","endsOn":"2027-01-31","issuedAt":1,"device":""}""")]
    [InlineData("""{"app":"demo","customer":"A","type":"paid","endsOn":"2027-01-31","issuedAt":1,"device":null}""")]
    public void Correctly_signed_but_broken_content_is_refused(string body)
    {
        var text = $"{TextCodec.ToBase64Url(TextCodec.ToUtf8("""{"alg":"EdDSA"}"""))}.{TextCodec.ToBase64Url(TextCodec.ToUtf8(body))}";
        var message = TextCodec.ToUtf8(text);
        var signature = new byte[Ed25519.SignatureSize];
        Ed25519.Sign(TextCodec.ReadKey(Keys.PrivateKey, "gk_private_")!, 0, message, 0, message.Length, signature, 0);

        var result = LicenseChecker.Check($"{text}.{TextCodec.ToBase64Url(signature)}", Options, now: Now);

        Assert.Equal(LicenseStatus.Invalid, result.Status);
        Assert.Equal(InvalidReason.Malformed, result.Reason);
        Assert.False(result.CanEdit);
        Assert.Null(result.License);
    }

    [Theory]
    [InlineData("..")]
    [InlineData("a.b.c")]
    [InlineData("a.b.c.d")]
    [InlineData("====.====.====")]
    [InlineData("bnVsbA.bnVsbA.bnVsbA")]
    [InlineData("_w._w._w")]
    [InlineData("ہاسٹل.ہاسٹل.ہاسٹل")]
    public void Strange_text_never_throws(string text) =>
        Assert.Equal(InvalidReason.Malformed, LicenseChecker.Check(text, Options).Reason);

    [Fact]
    public void Old_and_new_public_keys_work_together()
    {
        var next = LicenseSigner.CreateKeys();
        var both = new GraceKeyOptions("demo", next.PublicKey, Keys.PublicKey);
        Assert.Equal(LicenseStatus.Active, LicenseChecker.Check(Good, both, now: Now).Status);
        Assert.Equal(LicenseStatus.Active, LicenseChecker.Check(Make(next), both, now: Now).Status);
    }

    [Fact]
    public void Wrong_settings_throw()
    {
        Assert.Throws<ArgumentException>(() => new GraceKeyOptions("", Keys.PublicKey));
        Assert.Throws<ArgumentException>(() => new GraceKeyOptions("demo"));
        Assert.Throws<ArgumentException>(() => new GraceKeyOptions("demo", "abc"));
        Assert.DoesNotContain(Keys.PrivateKey, Assert.Throws<ArgumentException>(() => new GraceKeyOptions("demo", Keys.PrivateKey)).Message);
        Assert.Throws<ArgumentOutOfRangeException>(() => new GraceKeyOptions("demo", Keys.PublicKey) { GraceDays = -1 });
    }

    [Fact]
    public void Signer_refuses_bad_input_and_never_shows_the_key()
    {
        var end = new DateTime(2027, 1, 31);
        Assert.Throws<ArgumentException>(() => new NewLicense("", "A", LicenseType.Paid, end));
        Assert.Throws<ArgumentException>(() => new NewLicense("demo", "", LicenseType.Paid, end));
        Assert.Throws<ArgumentOutOfRangeException>(() => new NewLicense("demo", "A", (LicenseType)9, end));
        Assert.Throws<ArgumentOutOfRangeException>(() => new NewLicense("demo", "A", LicenseType.Paid, default));
        var input = new NewLicense("demo", "A", LicenseType.Paid, end);
        Assert.Throws<ArgumentException>(() => input.Device = "");
        Assert.DoesNotContain("secret-text", Assert.Throws<ArgumentException>(() => LicenseSigner.CreateLicense(input, "secret-text")).Message);
    }
}
