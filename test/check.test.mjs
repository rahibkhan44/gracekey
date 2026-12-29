import assert from "node:assert/strict";
import { createPrivateKey, createPublicKey, sign, verify } from "node:crypto";
import { readFileSync } from "node:fs";
import { test } from "node:test";
import { checkLicense } from "gracekey";
import { createKeys, createLicense, publicKeyFrom } from "gracekey/sign";

const { app, publicKey, cases } = JSON.parse(readFileSync(new URL("vectors.json", import.meta.url), "utf8"));
for (const { name, license, options, expected } of cases) {
  test(`shared case: ${name}`, () => {
    const result = checkLicense(license, { app, publicKey, ...options, now: new Date(options.now) });
    for (const [key, value] of Object.entries(expected)) assert.equal(result[key], value, key);
    assert.equal(result.canEdit, ["active", "grace"].includes(result.status));
  });
}

const keys = createKeys();
const now = new Date(2027, 0, 5, 12);
const input = { app: "demo", customer: "A", type: "paid", endsOn: "2027-01-31", now };
const good = createLicense(input, keys.privateKey);
const options = { app: "demo", publicKey: keys.publicKey, now };

test("changing any single character is refused", () => {
  for (let i = 0; i < good.length; i++) {
    const other = good[i] === "A" ? "B" : "A";
    const result = checkLicense(good.slice(0, i) + other + good.slice(i + 1), options);
    // The last character of base64url can carry unused bits. The content is still the same then.
    if (i === good.length - 1 && result.status === "active") continue;
    assert.equal(result.status, "invalid", `position ${i}`);
  }
});

test("Node's own crypto accepts our licenses, and we accept Node's", () => {
  const [h, b, s] = good.split(".");
  const x = keys.publicKey.slice("gk_public_".length);
  const d = keys.privateKey.slice("gk_private_".length);
  const jwk = { kty: "OKP", crv: "Ed25519", x };
  assert.ok(verify(null, Buffer.from(`${h}.${b}`), createPublicKey({ key: jwk, format: "jwk" }), Buffer.from(s, "base64url")));
  const theirs = sign(null, Buffer.from(`${h}.${b}`), createPrivateKey({ key: { ...jwk, d }, format: "jwk" }));
  assert.equal(checkLicense(`${h}.${b}.${theirs.toString("base64url")}`, options).status, "active");
});

test("correctly signed but broken content is refused", () => {
  const key = createPrivateKey({ key: { kty: "OKP", crv: "Ed25519", x: keys.publicKey.slice(10), d: keys.privateKey.slice(11) }, format: "jwk" });
  const base = { app: "demo", customer: "A", type: "paid", endsOn: "2027-01-31", issuedAt: 1 };
  const bad = [null, [], {}, { ...base, type: "free" }, { ...base, endsOn: "2027-02-31" }, { ...base, endsOn: "never" }, { ...base, issuedAt: "x" }, { ...base, device: 5 }, { ...base, device: "" }, { ...base, device: null }];
  for (const body of bad) {
    const message = [{ alg: "EdDSA" }, body].map((v) => Buffer.from(JSON.stringify(v)).toString("base64url")).join(".");
    const text = `${message}.${sign(null, Buffer.from(message), key).toString("base64url")}`;
    assert.deepEqual(checkLicense(text, options), { status: "invalid", canEdit: false, reason: "malformed" }, JSON.stringify(body));
  }
});

test("old and new public keys work together", () => {
  const next = createKeys();
  const publicKey = [next.publicKey, keys.publicKey];
  assert.equal(checkLicense(good, { ...options, publicKey }).status, "active");
  assert.equal(checkLicense(createLicense(input, next.privateKey), { ...options, publicKey }).status, "active");
});

test("wrong settings throw a clear error", () => {
  assert.throws(() => checkLicense(good, { ...options, publicKey: "abc" }), /publicKey must be/);
  assert.throws(() => checkLicense(good, { ...options, publicKey: keys.privateKey }), /publicKey must be/);
  assert.throws(() => checkLicense(good, { ...options, publicKey: [] }), /publicKey is required/);
  assert.throws(() => checkLicense(good, { ...options, app: "" }), /app is required/);
  assert.throws(() => checkLicense(good, { ...options, graceDays: -1 }), /graceDays/);
});

test("createLicense refuses bad input and never shows the key", () => {
  for (const change of [{ app: "" }, { customer: "" }, { type: "x" }, { endsOn: "2027-02-29" }, { endsOn: "31-01-2027" }, { device: "" }]) {
    assert.throws(() => createLicense({ ...input, ...change }, keys.privateKey), TypeError);
  }
  assert.throws(() => createLicense(input, "secret-text"), (e) => !e.message.includes("secret-text"));
  assert.equal(publicKeyFrom(keys.privateKey), keys.publicKey);
});
