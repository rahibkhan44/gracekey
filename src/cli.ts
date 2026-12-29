#!/usr/bin/env node
import { readFileSync, writeFileSync } from "node:fs";
import { parseArgs } from "node:util";
import { checkLicense } from "./check.js";
import { DAY_MS } from "./license.js";
import { createKeys, createLicense, publicKeyFrom } from "./sign.js";

const HELP = `GraceKey: licenses and free trials for your app

  gracekey keys                      Create your keys (once per app)
  gracekey create                    Create a license for a customer
      --app <name>                   Your app's name
      --customer <name>              Who it is for
      --ends <YYYY-MM-DD>            Last day, or use --days
      --days <number>                Number of days, counting today
      --trial                        A free trial (no extra days at the end)
      --device <id>                  Only works on this device
  gracekey check <license>           Show what is inside a license
      --app <name>

  --key <file>                       Private key file (default: gracekey.private.key)
`;

function lastDay(days: string): string {
  const count = Number(days);
  if (!Number.isInteger(count) || count < 1) throw new Error("--days must be a whole number, 1 or more");
  const now = new Date();
  const today = Date.UTC(now.getFullYear(), now.getMonth(), now.getDate());
  return new Date(today + (count - 1) * DAY_MS).toISOString().slice(0, 10);
}

function readKey(file: string): string {
  try {
    return readFileSync(file, "utf8").trim();
  } catch {
    throw new Error(`Cannot read ${file}. Run "gracekey keys" first, or use --key <file>`);
  }
}

function main(): void {
  const { values, positionals } = parseArgs({
    allowPositionals: true,
    options: {
      app: { type: "string" },
      customer: { type: "string" },
      ends: { type: "string" },
      days: { type: "string" },
      trial: { type: "boolean", default: false },
      device: { type: "string" },
      key: { type: "string", default: "gracekey.private.key" },
      help: { type: "boolean", short: "h", default: false },
    },
  });
  const [command, argument] = positionals;

  if (values.help || !command) {
    console.log(HELP);
  } else if (command === "keys") {
    const { publicKey, privateKey } = createKeys();
    try {
      // "wx" refuses to replace a file. Losing a private key means updating every installed app.
      writeFileSync(values.key, privateKey + "\n", { flag: "wx", mode: 0o600 });
    } catch (error) {
      if ((error as NodeJS.ErrnoException).code === "EEXIST") {
        throw new Error(`${values.key} already exists. Nothing was changed`);
      }
      throw error;
    }
    console.log(`Public key (put this in your app):\n${publicKey}\n`);
    console.log(`Private key saved in ${values.key}`);
    console.log("Keep it secret, keep a backup, and never put it in Git or in your app.");
  } else if (command === "create") {
    if (!values.app) throw new Error("--app is required");
    if (!values.customer) throw new Error("--customer is required");
    if ((values.ends === undefined) === (values.days === undefined)) throw new Error("Use --ends or --days, one of them");
    const license = createLicense(
      {
        app: values.app,
        customer: values.customer,
        type: values.trial ? "trial" : "paid",
        endsOn: values.ends ?? lastDay(values.days!),
        ...(values.device === undefined ? {} : { device: values.device }),
      },
      readKey(values.key),
    );
    console.log(license);
  } else if (command === "check") {
    if (!argument) throw new Error("Paste the license after the command");
    if (!values.app) throw new Error("--app is required");
    const result = checkLicense(argument, {
      app: values.app,
      publicKey: publicKeyFrom(readKey(values.key)),
      ...(values.device === undefined ? {} : { device: values.device }),
    });
    console.log(JSON.stringify(result, null, 2));
    if (!result.canEdit) process.exitCode = 1;
  } else {
    throw new Error(`Unknown command: ${command}. Run "gracekey --help"`);
  }
}

try {
  main();
} catch (error) {
  console.error((error as Error).message);
  process.exitCode = 1;
}
