import assert from "node:assert/strict";
import { spawnSync } from "node:child_process";
import { mkdtempSync, readFileSync, rmSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { fileURLToPath } from "node:url";
import { test } from "node:test";

const cli = fileURLToPath(new URL("../dist/cli.js", import.meta.url));

test("command line: keys, create, check", (t) => {
  const cwd = mkdtempSync(join(tmpdir(), "gracekey-"));
  t.after(() => rmSync(cwd, { recursive: true, force: true }));
  const run = (...args) => spawnSync(process.execPath, [cli, ...args], { cwd, encoding: "utf8" });

  assert.match(run("create", "--app", "a", "--customer", "b", "--days", "5").stderr, /gracekey keys/);
  const made = run("keys");
  assert.equal(made.status, 0);
  const secret = readFileSync(join(cwd, "gracekey.private.key"), "utf8").trim();
  assert.ok(!made.stdout.includes(secret), "the private key is never printed");
  assert.match(run("keys").stderr, /already exists/);
  assert.equal(readFileSync(join(cwd, "gracekey.private.key"), "utf8").trim(), secret, "the key was not replaced");

  const license = run("create", "--app", "demo", "--customer", "Ali", "--days", "10", "--trial").stdout.trim();
  const good = run("check", license, "--app", "demo");
  assert.equal(good.status, 0);
  const result = JSON.parse(good.stdout);
  assert.equal(result.license.type, "trial");
  assert.equal(result.daysLeft, 9, "10 days, counting today");
  assert.equal(run("check", license, "--app", "other").status, 1);
  assert.equal(run("create", "--app", "a", "--customer", "b").status, 1);
  assert.equal(run("create", "--app", "a", "--customer", "b", "--days", "0").status, 1);
  assert.equal(run("nonsense").status, 1);
});
