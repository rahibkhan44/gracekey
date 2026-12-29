import { checkLicense, type CheckOptions, type CheckResult } from "./check.js";

/** Where the app keeps its license. `localStorage` can be passed directly. */
export interface LicenseStorage {
  getItem(key: string): string | null | undefined | Promise<string | null | undefined>;
  setItem(key: string, value: string): unknown;
}

export interface GraceKeyOptions extends Omit<CheckOptions, "lastSeen" | "now"> {
  storage: LicenseStorage;
  /** Current time. Only useful in tests. */
  now?: () => Date;
}

export interface GraceKey {
  /** Checks the saved license. Call it when the app starts and about once an hour. */
  check(): Promise<CheckResult>;
  /** Checks a license the customer pasted, and saves it if it is genuine. */
  activate(text: string): Promise<CheckResult>;
}

interface Saved {
  license: string;
  lastSeen: number;
}

export function createGraceKey(options: GraceKeyOptions): GraceKey {
  const { storage, now = () => new Date(), ...settings } = options;
  const key = `gracekey:${settings.app}`;

  async function load(): Promise<Saved | null> {
    const text = await storage.getItem(key);
    if (!text) return null;
    try {
      const saved = JSON.parse(text) as Partial<Saved> | null;
      if (typeof saved?.license !== "string") return null;
      return { license: saved.license, lastSeen: Number.isFinite(saved.lastSeen) ? saved.lastSeen! : 0 };
    } catch {
      return null;
    }
  }

  async function run(license: string | undefined, lastSeen: number, mustSave: boolean): Promise<CheckResult> {
    const time = now();
    const result = checkLicense(license, { ...settings, lastSeen, now: time });
    if (license !== undefined && result.status !== "invalid") {
      const saved: Saved = { license, lastSeen: Math.max(lastSeen, time.getTime()) };
      try {
        await storage.setItem(key, JSON.stringify(saved));
      } catch (error) {
        // A full disk must not lock out a paying customer, but a new license has to be saved.
        if (mustSave) throw error;
      }
    }
    return result;
  }

  // One at a time, so a slow check can never overwrite a license that was just activated.
  let queue: Promise<unknown> = Promise.resolve();
  function inOrder<T>(task: () => Promise<T>): Promise<T> {
    const next = queue.then(task);
    queue = next.catch(() => undefined);
    return next;
  }

  return {
    check: () =>
      inOrder(async () => {
        const saved = await load();
        return run(saved?.license, saved?.lastSeen ?? 0, false);
      }),

    activate: (text) =>
      inOrder(async () => {
        const saved = await load();
        const license = text.replace(/\s+/g, "");
        if (!saved) return run(license, 0, true);
        // A newer license clears the remembered time. This rescues a customer whose clock
        // was once wrong and far ahead. An old license must not do this.
        const before = checkLicense(saved.license, { ...settings, now: now() });
        const after = checkLicense(license, { ...settings, now: now() });
        const isNewer =
          after.status !== "invalid" &&
          (before.status === "invalid" || after.license.issuedAt > before.license.issuedAt);
        return run(license, isNewer ? 0 : saved.lastSeen, true);
      }),
  };
}
