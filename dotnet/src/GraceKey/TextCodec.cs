using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace GraceKey;

internal static class TextCodec
{
    // Strict: throws on broken UTF-8 instead of replacing it.
    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    // The text is never placed in a web page, so letters such as "é" can stay as they are.
    private static readonly JsonWriterOptions JsonOptions = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public static byte[] ToUtf8(string text) => Utf8.GetBytes(text);

    public static string FromUtf8(byte[] bytes) => Utf8.GetString(bytes);

    public static string ToBase64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    public static byte[] FromBase64Url(string text)
    {
        foreach (var c in text)
        {
            if (c is not ((>= 'A' and <= 'Z') or (>= 'a' and <= 'z') or (>= '0' and <= '9') or '-' or '_'))
            {
                throw new FormatException("Invalid base64url character");
            }
        }

        var padded = text.Replace('-', '+').Replace('_', '/');
        return Convert.FromBase64String(padded.PadRight((padded.Length + 3) / 4 * 4, '='));
    }

    /// <summary>Removes the spaces and line breaks that chat apps and emails add to long text.</summary>
    public static string RemoveSpaces(string? text)
    {
        if (text is null) return "";
        var result = new StringBuilder(text.Length);
        foreach (var c in text)
        {
            // The same characters as \s in JavaScript, so both versions accept the same text.
            var isSpace = (char.IsWhiteSpace(c) && c != '\u0085') || c == '\uFEFF';
            if (!isSpace) result.Append(c);
        }

        return result.ToString();
    }

    /// <summary>Reads a key. Returns null if the text is not one.</summary>
    public static byte[]? ReadKey(string? key, string prefix)
    {
        if (key is null || !key.StartsWith(prefix, StringComparison.Ordinal)) return null;
        try
        {
            var bytes = FromBase64Url(key.Substring(prefix.Length));
            return bytes.Length == 32 ? bytes : null;
        }
        catch (FormatException)
        {
            return null;
        }
    }

    public static string WriteJson(Action<Utf8JsonWriter> properties)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, JsonOptions))
        {
            writer.WriteStartObject();
            properties(writer);
            writer.WriteEndObject();
        }

        return FromUtf8(stream.ToArray());
    }

    public static string? JsonText(JsonElement value, string name) =>
        value.TryGetProperty(name, out var item) && item.ValueKind == JsonValueKind.String ? item.GetString() : null;

    public static double? JsonNumber(JsonElement value, string name) =>
        value.TryGetProperty(name, out var item) && item.ValueKind == JsonValueKind.Number
        && item.TryGetDouble(out var number) && !double.IsNaN(number) && !double.IsInfinity(number)
            ? number
            : null;
}
