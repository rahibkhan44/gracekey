# GraceKey

App licenses and free trials that don't lock out your customer the day a payment is late.

- **Works offline.** No server and no account. The license is signed text that your app checks by itself.
- **Extra days.** When paid time ends, the app keeps working for 7 more days. After that, you make it read-only.
- **Any payment method.** Cash, bank transfer or card: you get paid, then you send a license.
- **Any JavaScript app.** Tauri, Electron or a web view. The core uses no framework.
- **.NET apps too.** See [GraceKey for .NET](dotnet/README.md). The same license works in both.

> Version 0.1. It is new, so try it with a test app first.
>
> **Not on npm yet.** The `npm` and `npx` commands below will work once it is published. Until this note is gone, please do not install a package called `gracekey` from npm.

## Set it up with an AI assistant

Paste this into Claude Code, Codex or a similar tool:

```text
Add GraceKey (npm package "gracekey") to this app. Read its README first.
1. Install it. Ask me to run "npx gracekey keys" myself, outside this repo, and to give you only the public key.
2. Create one GraceKey client with createGraceKey. Use this app's normal storage.
3. Call check() when the app starts and once an hour.
4. When canEdit is false, block adding, editing and deleting. Viewing and exporting must still work.
5. Show a renew message when status is "grace", and a screen to paste a license.
Never import "gracekey/sign" in the app, and never ask for or store the private key.
```

## 1. Create your keys (once)

```sh
npm install gracekey
npx gracekey keys
```

This prints your **public key**, which goes in your app. It saves your **private key** in `gracekey.private.key`.
Keep that file secret and keep a backup. Anyone who has it can create licenses for your app. If you lose it, you have to update every installed app.

## 2. Add it to your app

```ts
import { createGraceKey } from "gracekey";

const gracekey = createGraceKey({
  app: "my-app",
  publicKey: "gk_public_...",
  storage: localStorage, // or anything with getItem and setItem
});

const result = await gracekey.check();

if (!result.canEdit) showReadOnly();
if (result.status === "grace") showMessage(`Please renew. Days left: ${result.daysLeft}`);

// When the customer pastes a license:
await gracekey.activate(pastedText);
```

## 3. Send a license

```sh
# 10-day free trial, counting today
npx gracekey create --app my-app --customer "Green Shop" --days 10 --trial

# Paid until a date
npx gracekey create --app my-app --customer "Green Shop" --ends 2027-01-31
```

Send the text to your customer. To renew, send a new one.

You can also create licenses in your own server code:

```ts
import { createLicense } from "gracekey/sign"; // never in the app itself

const text = createLicense(
  { app: "my-app", customer: "Green Shop", type: "paid", endsOn: "2027-01-31" },
  process.env.GRACEKEY_PRIVATE_KEY!,
);
```

## What the app gets back

| `status` | `canEdit` | Meaning |
|---|---|---|
| `active` | `true` | The trial or paid time is running |
| `grace` | `true` | Paid time is over and the extra days are running |
| `ended` | `false` | Time is over |
| `clock_changed` | `false` | The device clock was moved back by more than a day |
| `invalid` | `false` | See `reason`: `missing`, `malformed`, `bad_signature`, `wrong_app` or `wrong_device` |

`daysLeft` counts full days after today, so it is `0` on the last day. Days follow the device's own time zone.

GraceKey only gives you the answer. Your app decides what to block. Please let customers view and export their own data at all times.

## Options

| Option | Default | Use |
|---|---|---|
| `graceDays` | `7` | Extra days after paid time. Trials get none |
| `device` | none | This device's ID, for licenses created with `--device` |
| `publicKey` | required | One key, or a list while you change keys |

`checkLicense(text, options)` does one check without saving anything. If you use it, save the latest time yourself and pass it as `lastSeen`.

## If the clock was wrong

If a device's clock was far ahead once and is then corrected, the app shows `clock_changed`. Send that customer a new license and it works again.

## Limits

- **You cannot cancel a license early.** There is no server, so it works until its last day. Use short periods, such as one month.
- **A license can be shared** unless you lock it to a device.
- **The clock check can be tricked.** Someone who clears the app's data and also moves the clock back can use an ended license again.
- **It stops easy cheating, not experts.** Someone skilled can change an app's code and remove the check. This is true for every check that runs on the customer's device.
- **The license is not encrypted.** Do not put private information in `customer`.

## Other languages

A license is a standard JWT signed with Ed25519 (`alg: "EdDSA"`), so most languages can read it.
[`test/vectors.json`](test/vectors.json) has 20 licenses with the correct answers, for testing a version in another language.

## Development

```sh
npm install
npm test
```

Needs Node.js 20.19 or newer. Signatures use [@noble/curves](https://github.com/paulmillr/noble-curves), the only dependency.

MIT license.
