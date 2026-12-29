import assert from "node:assert/strict";
import { test } from "node:test";
import { createGraceKey } from "gracekey";
import { createKeys, createLicense } from "gracekey/sign";

const keys = createKeys();
const day = (month, date) => new Date(2027, month - 1, date, 12);
const make = (issued, endsOn, extra = {}) =>
  createLicense({ app: "demo", customer: "A", type: "paid", endsOn, now: issued, ...extra }, keys.privateKey);

function setup() {
  const data = new Map();
  const phone = { time: day(1, 1) };
  const storage = { getItem: (k) => data.get(k) ?? null, setItem: (k, v) => void data.set(k, v) };
  const open = () => createGraceKey({ app: "demo", publicKey: keys.publicKey, storage, now: () => phone.time });
  return { data, phone, storage, open };
}

test("a customer's whole story: trial, ended, paid, late, read-only, renewed", async () => {
  const { phone, open } = setup();
  assert.equal((await open().check()).reason, "missing");
  await open().activate(make(day(1, 1), "2027-01-10", { type: "trial" }));
  phone.time = day(1, 10);
  assert.equal((await open().check()).status, "active");
  phone.time = day(1, 11);
  assert.equal((await open().check()).status, "ended");
  assert.equal((await open().activate(make(day(1, 11), "2027-02-10"))).status, "active");
  phone.time = day(2, 12);
  assert.equal((await open().check()).status, "grace");
  phone.time = day(2, 18);
  assert.equal((await open().check()).status, "ended");
  assert.equal((await open().activate(make(day(2, 18), "2027-03-17"))).status, "active");
  assert.equal((await open().check()).status, "active");
});

test("moving the clock back does not bring back an ended license", async () => {
  const { phone, open } = setup();
  const license = make(day(1, 1), "2027-01-31");
  await open().activate(license);
  phone.time = day(3, 1);
  assert.equal((await open().check()).status, "ended");
  phone.time = day(1, 15);
  assert.equal((await open().check()).status, "clock_changed");
  assert.equal((await open().activate(license)).status, "clock_changed", "pasting it again must not help");
  assert.equal((await open().activate(make(day(1, 1), "2027-01-31", { customer: "B" }))).status, "clock_changed");
});

test("a new license rescues a customer whose clock was far ahead once", async () => {
  const { phone, open } = setup();
  await open().activate(make(day(1, 1), "2027-06-30"));
  phone.time = new Date(2035, 0, 1);
  await open().check();
  phone.time = day(1, 5);
  assert.equal((await open().check()).status, "clock_changed");
  assert.equal((await open().activate(make(day(1, 5), "2027-06-30"))).status, "active");
  assert.equal((await open().check()).status, "active");
});

test("a wrong paste does not remove the working license", async () => {
  const { open } = setup();
  await open().activate(make(day(1, 1), "2027-01-31"));
  assert.equal((await open().activate("wrong text")).status, "invalid");
  assert.equal((await open().check()).status, "active");
});

test("damaged saved data asks for the license again instead of crashing", async () => {
  const { data, open } = setup();
  for (const text of ["{", "null", "5", '{"license":5}', "[]"]) {
    data.set("gracekey:demo", text);
    assert.equal((await open().check()).reason, "missing", text);
  }
});

test("a failed save does not lock out the customer, but activate reports it", async () => {
  const { storage, open } = setup();
  const app = open();
  await app.activate(make(day(1, 1), "2027-01-31"));
  storage.setItem = () => { throw new Error("disk full"); };
  assert.equal((await app.check()).status, "active");
  await assert.rejects(app.activate(make(day(1, 2), "2027-02-28")), /disk full/);
  assert.equal((await app.check()).status, "active", "still usable after the error");
});

test("a slow check cannot overwrite a new license", async () => {
  const data = new Map();
  const wait = (ms) => new Promise((r) => setTimeout(r, ms));
  const storage = {
    getItem: async (k) => { const v = data.get(k); await wait(20); return v; },
    setItem: async (k, v) => { await wait(5); data.set(k, v); },
  };
  const app = createGraceKey({ app: "demo", publicKey: keys.publicKey, storage, now: () => day(1, 5) });
  await app.activate(make(day(1, 1), "2027-01-31"));
  const newer = make(day(1, 5), "2027-02-28");
  await Promise.all([app.check(), app.activate(newer), app.check()]);
  assert.equal((await app.check()).license.endsOn, "2027-02-28");
});
