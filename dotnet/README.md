# GraceKey for .NET

App licenses and free trials that don't lock out your customer the day a payment is late.

- **Works offline.** No server and no account. The license is signed text that your app checks by itself.
- **Extra days.** When paid time ends, the app keeps working for 7 more days. After that, you make it read-only.
- **Any payment method.** Cash, bank transfer or card: you get paid, then you send a license.
- **New and old .NET.** Targets .NET 8 and .NET Standard 2.0, so .NET Framework apps can use it too.

> Version 0.1. It is new, so try it with a test app first.

## 1. Create your keys (once)

```sh
dotnet add package GraceKey
```

Run this in a small console project on your own computer, not in your app:

```csharp
using GraceKey.Signing;

var keys = LicenseSigner.CreateKeys();
File.WriteAllText("gracekey.private.key", keys.PrivateKey);
Console.WriteLine(keys.PublicKey);
```

The **public key** goes in your app. Keep the **private key** file secret, keep a backup, and never put it in Git.
Anyone who has it can create licenses for your app. If you lose it, you have to update every installed app.

## 2. Add it to your app

```csharp
using GraceKey;

var file = Path.Combine(
    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MyApp", "license.json");

var gracekey = new GraceKeyClient(
    new GraceKeyOptions("my-app", "gk_public_..."),
    new FileLicenseStorage(file));

// When the app starts, and about once an hour:
var result = await gracekey.CheckAsync();

if (!result.CanEdit) ShowReadOnly();
if (result.Status == LicenseStatus.Grace) ShowMessage($"Please renew. Days left: {result.DaysLeft}");

// When the customer pastes a license:
await gracekey.ActivateAsync(pastedText);
```

To keep the license somewhere else, write your own `ILicenseStorage`. It has two methods.

## 3. Send a license

On your own computer or server, never in the app itself:

```csharp
using GraceKey;
using GraceKey.Signing;

var privateKey = File.ReadAllText("gracekey.private.key").Trim();

// 10-day free trial, counting today
var trial = new NewLicense("my-app", "Green Shop", LicenseType.Trial, DateTime.Today.AddDays(9));

// Paid until a date
var paid = new NewLicense("my-app", "Green Shop", LicenseType.Paid, new DateTime(2027, 1, 31));

Console.WriteLine(LicenseSigner.CreateLicense(paid, privateKey));
```

Send the text to your customer. To renew, send a new one.

## What the app gets back

| `Status` | `CanEdit` | Meaning |
|---|---|---|
| `Active` | `true` | The trial or paid time is running |
| `Grace` | `true` | Paid time is over and the extra days are running |
| `Ended` | `false` | Time is over |
| `ClockChanged` | `false` | The device clock was moved back by more than a day |
| `Invalid` | `false` | See `Reason`: `Missing`, `Malformed`, `BadSignature`, `WrongApp` or `WrongDevice` |

`DaysLeft` counts full days after today, so it is `0` on the last day. Days follow the device's own time zone.

GraceKey only gives you the answer. Your app decides what to block. Please let customers view and export their own data at all times.

## Options

- `GraceDays`: extra days after paid time. The default is 7. Trials get none.
- `Device`: this device's ID, for licenses created with `Device`.
- Pass more than one public key to `GraceKeyOptions` while you change keys.

If a device's clock was far ahead once and is then corrected, the app shows `ClockChanged`. Send that customer a new license and it works again.

## Using an AI coding agent?

The package includes a short [skill](https://github.com/rahibkhan44/gracekey/blob/main/dotnet/src/GraceKey/skills/gracekey-usage/SKILL.md) that shows an agent how to use it safely. To copy it into your repository:

```sh
dotnet tool install --global dotnet-package-skills --prerelease
dotnet-package-skills install
```

## Limits

- **You cannot cancel a license early.** There is no server, so it works until its last day. Use short periods, such as one month.
- **A license can be shared** unless you lock it to a device.
- **The clock check can be tricked.** Someone who deletes the saved file and also moves the clock back can use an ended license again.
- **It stops easy cheating, not experts.** Someone skilled can change an app's code and remove the check. This is true for every check that runs on the customer's device.
- **The license is not encrypted.** Do not put private information in the customer name.

## Works with the JavaScript version

Licenses are the same in both. One made with .NET works in a JavaScript app, and the other way round.
Both versions are tested with the same [20 cases](https://github.com/rahibkhan44/gracekey/blob/main/test/vectors.json).

Signatures use [BouncyCastle.Cryptography](https://www.nuget.org/packages/BouncyCastle.Cryptography). MIT license.
