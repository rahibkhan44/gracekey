---
name: gracekey-usage
description: >
  Correct usage of the GraceKey .NET package: offline app licenses, free trials, extra days for late payers
  and read-only mode, without a license server. Use when writing or reviewing code with GraceKeyClient,
  GraceKeyOptions, LicenseChecker or LicenseSigner, or when adding a trial, a license key, a subscription end
  date or a renewal message to a WPF, WinForms, MAUI or console app that references GraceKey.
---

# GraceKey

This page is enough for normal use. The package's README has the background.

There are two sides, and they must stay apart:

- **The app** has the public key and checks licenses.
- **The seller's own computer** has the private key and creates licenses.

## Rules

- **Never create, read, print or store the seller's real private key.** Anyone who has it can make free licenses. Give the seller the code below, to run in a separate folder outside this repository, and ask for the public key only.
- **Never use `GraceKey.Signing` in the app,** or in any project that is shipped with it.
- **The app cannot start a trial by itself.** A trial is a license too, so the seller creates and sends one. Do not add a hidden trial with a saved start date.
- **Until you have the public key, use the placeholder `"gk_public_REPLACE_ME"`** and tell the user. The app builds, and `GraceKeyOptions` throws a clear error at startup.
- **When `CanEdit` is false, block adding, editing and deleting. Viewing and exporting must always work.** It is the customer's data.
- **Throwaway test keys are fine.** To try the whole flow, call `LicenseSigner.CreateKeys()` in a test project and keep those keys in memory only.

## The app

```csharp
using GraceKey;

var file = Path.Combine(
    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MyApp", "license.json");
var gracekey = new GraceKeyClient(
    new GraceKeyOptions("my-app", "gk_public_REPLACE_ME"), new FileLicenseStorage(file)); // one for the whole app

var result = await gracekey.CheckAsync();         // at startup, about once an hour, and before a change
await gracekey.ActivateAsync(pastedText);         // saves it if it is genuine, and returns the same kind of result
```

In a Windows console app, `Console.ReadLine()` cuts typed or pasted lines at 254 characters, and a license is longer. Read it through a `StreamReader` with a bigger buffer.

Put the `CanEdit` check in the one place that all changes go through, not only in buttons.

| `Status` | `CanEdit` | Tell the customer |
|---|---|---|
| `Active` | yes | Nothing, or `DaysLeft` near the end |
| `Grace` | yes | "Please renew. Days left: `DaysLeft`" (paid licenses only, 7 days by default) |
| `Ended` | no | "Your time is over. You can still see and export everything." Show where to paste a license |
| `ClockChanged` | no | "Check the date on this computer." If the date is right, the seller sends a new license |
| `Invalid` | no | `Reason` is `Missing` on first use. Otherwise the text is wrong, for another app or for another device |

`DaysLeft` is 0 on the last day. `License` is null when the status is `Invalid`.

## The seller's tool

A separate console project, outside the app's repository:

```csharp
using GraceKey;
using GraceKey.Signing;

// Once per app. Save the private key in a safe place, with a backup.
var keys = LicenseSigner.CreateKeys();
File.WriteAllText("gracekey.private.key", keys.PrivateKey);
Console.WriteLine(keys.PublicKey);

// For each customer. The app name must be the same as in GraceKeyOptions.
var trial = new NewLicense("my-app", "Green Shop", LicenseType.Trial, DateTime.Today.AddDays(9)); // 10 days with today
Console.WriteLine(LicenseSigner.CreateLicense(trial, File.ReadAllText("gracekey.private.key").Trim()));
```

- **Renewing:** count the new period from the old end date if that is still in the future, so that a customer who pays early does not lose days.
- The code must refuse to replace an existing private key file. A lost key means updating every installed app.
- `customer` can be read by anyone, so keep private details out of it.

## Not supported

Cancelling a license before its end date, counting users, and hiding the license content. There is no server. Use short periods, such as one month, and say so instead of working around it.
