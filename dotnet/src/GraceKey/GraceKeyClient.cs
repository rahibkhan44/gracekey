using System.Text.Json;

namespace GraceKey;

/// <summary>Checks and saves your app's license. Create one and keep it while the app runs.</summary>
public sealed class GraceKeyClient
{
    private readonly GraceKeyOptions _options;
    private readonly ILicenseStorage _storage;
    private readonly Func<DateTimeOffset> _clock;

    // One at a time, so a slow check can never overwrite a license that was just activated.
    private readonly SemaphoreSlim _turn = new(1, 1);

    /// <summary>Creates the client.</summary>
    /// <param name="options">Your app's settings.</param>
    /// <param name="storage">Where the license is kept.</param>
    /// <param name="clock">Current time. Only useful in tests.</param>
    public GraceKeyClient(GraceKeyOptions options, ILicenseStorage storage, Func<DateTimeOffset>? clock = null)
    {
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _storage = storage ?? throw new ArgumentNullException(nameof(storage));
        _clock = clock ?? (() => DateTimeOffset.Now);
    }

    /// <summary>Checks the saved license. Call it when the app starts and about once an hour.</summary>
    public Task<CheckResult> CheckAsync() => InOrder(async () =>
    {
        var (license, lastSeen) = await LoadAsync().ConfigureAwait(false);
        return await RunAsync(license, lastSeen, mustSave: false).ConfigureAwait(false);
    });

    /// <summary>Checks a license the customer pasted, and saves it if it is genuine.</summary>
    public Task<CheckResult> ActivateAsync(string? text) => InOrder(async () =>
    {
        var (saved, lastSeen) = await LoadAsync().ConfigureAwait(false);
        var license = TextCodec.RemoveSpaces(text);

        // A newer license clears the remembered time. This rescues a customer whose clock
        // was once wrong and far ahead. An old license must not do this.
        var before = LicenseChecker.Check(saved, _options, 0, _clock()).License;
        var after = LicenseChecker.Check(license, _options, 0, _clock()).License;
        var isNewer = after is not null && (before is null || after.IssuedAt > before.IssuedAt);
        return await RunAsync(license, isNewer ? 0 : lastSeen, mustSave: true).ConfigureAwait(false);
    });

    private async Task<CheckResult> RunAsync(string? license, double lastSeen, bool mustSave)
    {
        var now = _clock();
        var result = LicenseChecker.Check(license, _options, lastSeen, now);
        if (license is null || result.Status == LicenseStatus.Invalid) return result;

        // The same shape as the JavaScript version saves.
        var text = TextCodec.WriteJson(writer =>
        {
            writer.WriteString("license", license);
            writer.WriteNumber("lastSeen", Math.Max(lastSeen, now.ToUnixTimeMilliseconds()));
        });
        try
        {
            await _storage.WriteAsync(text).ConfigureAwait(false);
        }
        catch (Exception) when (!mustSave)
        {
            // A full disk must not lock out a paying customer, but a new license has to be saved.
        }

        return result;
    }

    private async Task<(string? License, double LastSeen)> LoadAsync()
    {
        var text = await _storage.ReadAsync().ConfigureAwait(false);
        if (string.IsNullOrEmpty(text)) return (null, 0);
        try
        {
            using var json = JsonDocument.Parse(text!);
            if (json.RootElement.ValueKind != JsonValueKind.Object) return (null, 0);
            return TextCodec.JsonText(json.RootElement, "license") is { } license
                ? (license, TextCodec.JsonNumber(json.RootElement, "lastSeen") ?? 0)
                : (null, 0);
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException)
        {
            return (null, 0);
        }
    }

    private async Task<CheckResult> InOrder(Func<Task<CheckResult>> task)
    {
        await _turn.WaitAsync().ConfigureAwait(false);
        try
        {
            return await task().ConfigureAwait(false);
        }
        finally
        {
            _turn.Release();
        }
    }
}
