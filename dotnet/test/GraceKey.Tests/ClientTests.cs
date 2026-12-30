using GraceKey.Signing;
using Xunit;

namespace GraceKey.Tests;

public sealed class ClientTests : IDisposable
{
    private static readonly KeyPair Keys = LicenseSigner.CreateKeys();
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "gracekey-" + Guid.NewGuid().ToString("N"));
    private DateTimeOffset _now = Day(1, 1);

    private string FilePath => Path.Combine(_folder, "app", "license.json");

    public void Dispose()
    {
        if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
    }

    private static DateTimeOffset Day(int month, int day, int year = 2027) => new(new DateTime(year, month, day, 12, 0, 0, DateTimeKind.Local));

    private static string Make(DateTimeOffset issued, int endMonth, int endDay, LicenseType type = LicenseType.Paid, string customer = "A") =>
        LicenseSigner.CreateLicense(new NewLicense("demo", customer, type, new DateTime(2027, endMonth, endDay)), Keys.PrivateKey, issued);

    // A new client each time, like closing and opening the app.
    private GraceKeyClient Open(ILicenseStorage? storage = null) =>
        new(new GraceKeyOptions("demo", Keys.PublicKey), storage ?? new FileLicenseStorage(FilePath), () => _now);

    private async Task<LicenseStatus> StatusAsync() => (await Open().CheckAsync()).Status;

    [Fact]
    public async Task A_customers_whole_story()
    {
        Assert.Equal(InvalidReason.Missing, (await Open().CheckAsync()).Reason);
        await Open().ActivateAsync(Make(Day(1, 1), 1, 10, LicenseType.Trial));
        _now = Day(1, 10);
        Assert.Equal(LicenseStatus.Active, await StatusAsync());
        _now = Day(1, 11);
        Assert.Equal(LicenseStatus.Ended, await StatusAsync());
        Assert.Equal(LicenseStatus.Active, (await Open().ActivateAsync(Make(Day(1, 11), 2, 10))).Status);
        _now = Day(2, 12);
        Assert.Equal(LicenseStatus.Grace, await StatusAsync());
        _now = Day(2, 18);
        Assert.Equal(LicenseStatus.Ended, await StatusAsync());
        Assert.Equal(LicenseStatus.Active, (await Open().ActivateAsync(Make(Day(2, 18), 3, 17))).Status);
        Assert.Equal(LicenseStatus.Active, await StatusAsync());
    }

    [Fact]
    public async Task Moving_the_clock_back_does_not_bring_back_an_ended_license()
    {
        var license = Make(Day(1, 1), 1, 31);
        await Open().ActivateAsync(license);
        _now = Day(3, 1);
        Assert.Equal(LicenseStatus.Ended, await StatusAsync());
        _now = Day(1, 15);
        Assert.Equal(LicenseStatus.ClockChanged, await StatusAsync());
        Assert.Equal(LicenseStatus.ClockChanged, (await Open().ActivateAsync(license)).Status);
        Assert.Equal(LicenseStatus.ClockChanged, (await Open().ActivateAsync(Make(Day(1, 1), 1, 31, customer: "B"))).Status);
    }

    [Fact]
    public async Task A_new_license_rescues_a_customer_whose_clock_was_far_ahead()
    {
        await Open().ActivateAsync(Make(Day(1, 1), 6, 30));
        _now = Day(1, 1, 2035);
        await Open().CheckAsync();
        _now = Day(1, 5);
        Assert.Equal(LicenseStatus.ClockChanged, await StatusAsync());
        Assert.Equal(LicenseStatus.Active, (await Open().ActivateAsync(Make(Day(1, 5), 6, 30))).Status);
        Assert.Equal(LicenseStatus.Active, await StatusAsync());
    }

    [Fact]
    public async Task A_wrong_paste_does_not_remove_the_working_license()
    {
        await Open().ActivateAsync(Make(Day(1, 1), 1, 31));
        Assert.Equal(InvalidReason.Malformed, (await Open().ActivateAsync("wrong text")).Reason);
        Assert.Equal(InvalidReason.Missing, (await Open().ActivateAsync(null)).Reason);
        Assert.Equal(LicenseStatus.Active, await StatusAsync());
    }

    [Theory]
    [InlineData("")]
    [InlineData("{")]
    [InlineData("null")]
    [InlineData("5")]
    [InlineData("[]")]
    [InlineData("""{"license":5}""")]
    public async Task Damaged_saved_data_asks_for_the_license_again(string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, text);
        Assert.Equal(InvalidReason.Missing, (await Open().CheckAsync()).Reason);
        Assert.Equal(LicenseStatus.Active, (await Open().ActivateAsync(Make(Day(1, 1), 1, 31))).Status);
    }

    [Fact]
    public async Task A_failed_save_does_not_lock_out_the_customer_but_activate_reports_it()
    {
        var storage = new MemoryStorage();
        var app = Open(storage);
        await app.ActivateAsync(Make(Day(1, 1), 1, 31));
        storage.Full = true;
        Assert.Equal(LicenseStatus.Active, (await app.CheckAsync()).Status);
        await Assert.ThrowsAsync<IOException>(() => app.ActivateAsync(Make(Day(1, 2), 2, 28)));
        Assert.Equal(LicenseStatus.Active, (await app.CheckAsync()).Status);
    }

    [Fact]
    public async Task A_slow_check_cannot_overwrite_a_new_license()
    {
        _now = Day(1, 5);
        var app = Open(new MemoryStorage { Delay = 20 });
        await app.ActivateAsync(Make(Day(1, 1), 1, 31));
        await Task.WhenAll(app.CheckAsync(), app.ActivateAsync(Make(Day(1, 5), 2, 28)), app.CheckAsync());
        Assert.Equal(new DateTime(2027, 2, 28), (await app.CheckAsync()).License!.EndsOn);
    }

    [Fact]
    public async Task Saving_leaves_one_file_and_no_leftovers()
    {
        await Open().ActivateAsync(Make(Day(1, 1), 1, 31));
        await Open().CheckAsync();
        Assert.Equal(FilePath, Assert.Single(Directory.GetFiles(Path.GetDirectoryName(FilePath)!)));
    }

    private sealed class MemoryStorage : ILicenseStorage
    {
        private string? _text;

        public bool Full { get; set; }

        public int Delay { get; set; }

        public async Task<string?> ReadAsync()
        {
            var text = _text;
            await Task.Delay(Delay);
            return text;
        }

        public async Task WriteAsync(string text)
        {
            if (Full) throw new IOException("disk full");
            await Task.Delay(Delay / 4);
            _text = text;
        }
    }
}
