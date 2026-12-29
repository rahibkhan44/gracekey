// Writes test/vectors.json: licenses with known answers, for GraceKey in other languages.
// The key below is for tests only. Run: npm run build && node scripts/make-vectors.mjs
import { writeFileSync } from "node:fs";
import { createLicense, publicKeyFrom } from "../dist/sign.js";

const privateKey = "gk_private_" + Buffer.alloc(32, 7).toString("base64url");
const otherKey = "gk_private_" + Buffer.alloc(32, 8).toString("base64url");
const publicKey = publicKeyFrom(privateKey);
const now = new Date("2027-01-01T12:00:00Z");
const base = { app: "demo", customer: "Café ہاسٹل 🏠", type: "paid", endsOn: "2027-01-31", now };
const paid = createLicense(base, privateKey);
const trial = createLicense({ ...base, type: "trial", endsOn: "2027-01-10" }, privateKey);
const locked = createLicense({ ...base, device: "device-1" }, privateKey);
const [h, b, s] = paid.split(".");
const changed = [h, Buffer.from(Buffer.from(b, "base64url").toString().replace("2027-01-31", "2099-01-31")).toString("base64url"), s].join(".");
const none = [Buffer.from('{"alg":"none"}').toString("base64url"), b, ""].join(".");

const at = (day) => `${day}T12:00:00`; // local time on the device
const cases = [
  ["paid, first day", paid, { now: at("2027-01-02") }, { status: "active", daysLeft: 29 }],
  ["paid, last day", paid, { now: at("2027-01-31") }, { status: "active", daysLeft: 0 }],
  ["paid, first extra day", paid, { now: at("2027-02-01") }, { status: "grace", daysLeft: 6 }],
  ["paid, last extra day", paid, { now: at("2027-02-07") }, { status: "grace", daysLeft: 0 }],
  ["paid, after the extra days", paid, { now: at("2027-02-08") }, { status: "ended", daysLeft: 0 }],
  ["paid, no extra days allowed", paid, { now: at("2027-02-01"), graceDays: 0 }, { status: "ended", daysLeft: 0 }],
  ["trial, last day", trial, { now: at("2027-01-10") }, { status: "active", daysLeft: 0 }],
  ["trial, day after", trial, { now: at("2027-01-11") }, { status: "ended", daysLeft: 0 }],
  ["right device", locked, { now: at("2027-01-02"), device: "device-1" }, { status: "active", daysLeft: 29 }],
  ["wrong device", locked, { now: at("2027-01-02"), device: "device-2" }, { status: "invalid", reason: "wrong_device" }],
  ["device not given", locked, { now: at("2027-01-02") }, { status: "invalid", reason: "wrong_device" }],
  ["wrong app", createLicense({ ...base, app: "other" }, privateKey), { now: at("2027-01-02") }, { status: "invalid", reason: "wrong_app" }],
  ["changed end date", changed, { now: at("2027-01-02") }, { status: "invalid", reason: "bad_signature" }],
  ["signed with another key", createLicense(base, otherKey), { now: at("2027-01-02") }, { status: "invalid", reason: "bad_signature" }],
  ["no signature", none, { now: at("2027-01-02") }, { status: "invalid", reason: "malformed" }],
  ["random text", "hello", { now: at("2027-01-02") }, { status: "invalid", reason: "malformed" }],
  ["empty", "", { now: at("2027-01-02") }, { status: "invalid", reason: "missing" }],
  ["spaces and line breaks", `  ${paid.slice(0, 50)}\r\n ${paid.slice(50)}\n`, { now: at("2027-01-02") }, { status: "active", daysLeft: 29 }],
  ["clock before the license was made", paid, { now: at("2026-12-25") }, { status: "clock_changed", daysLeft: 0 }],
  ["clock moved back after use", paid, { now: at("2027-01-20"), lastSeen: Date.parse("2027-03-01T12:00:00Z") }, { status: "clock_changed", daysLeft: 0 }],
].map(([name, license, options, expected]) => ({ name, license, options, expected }));

writeFileSync(new URL("../test/vectors.json", import.meta.url), JSON.stringify({ app: "demo", publicKey, cases }, null, 2) + "\n");
console.log(`${cases.length} cases written`);
