namespace GraceKey;

/// <summary>Your app's settings.</summary>
public sealed class GraceKeyOptions
{
    private int _graceDays = 7;

    /// <summary>Creates the settings.</summary>
    /// <param name="app">Your app's name, the same as in the licenses.</param>
    /// <param name="publicKeys">Your public key. Pass several while you change keys.</param>
    public GraceKeyOptions(string app, params string[] publicKeys)
    {
        if (string.IsNullOrEmpty(app)) throw new ArgumentException("GraceKey: app is required", nameof(app));
        if (publicKeys is null || publicKeys.Length == 0)
        {
            throw new ArgumentException("GraceKey: a public key is required", nameof(publicKeys));
        }

        App = app;
        Keys = Array.ConvertAll(publicKeys, key =>
            TextCodec.ReadKey(key, License.PublicPrefix) ?? throw new ArgumentException(
                $"GraceKey: this is not a complete public key. It must start with \"{License.PublicPrefix}\"", nameof(publicKeys)));
    }

    /// <summary>Your app's name.</summary>
    public string App { get; }

    /// <summary>This device's ID. Needed only for licenses that are locked to a device.</summary>
    public string? Device { get; set; }

    /// <summary>Extra days after paid time ends. Default 7. Trials never get extra days.</summary>
    public int GraceDays
    {
        get => _graceDays;
        set => _graceDays = value >= 0
            ? value
            : throw new ArgumentOutOfRangeException(nameof(value), "GraceKey: GraceDays must be 0 or more");
    }

    internal byte[][] Keys { get; }
}
