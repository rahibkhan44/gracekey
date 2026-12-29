import { ed25519 } from "@noble/curves/ed25519.js";
import { bytesToUtf8, fromBase64Url, utf8ToBytes } from "./encoding.js";
import { DAY_MS, PUBLIC_PREFIX, dayNumber, localDayNumber, parseLicense, type License } from "./license.js";

export type InvalidReason = "missing" | "malformed" | "bad_signature" | "wrong_app" | "wrong_device";

export type CheckResult =
  | {
      /** `active`: normal use. `grace`: paid time is over, but the extra days are running. */
      status: "active" | "grace";
      canEdit: true;
      license: License;
      /** Full days left after today: until `endsOn` when active, until read-only when in grace. */
      daysLeft: number;
    }
  | {
      /** `ended`: time is over. `clock_changed`: the device clock was moved back. */
      status: "ended" | "clock_changed";
      canEdit: false;
      license: License;
      daysLeft: 0;
    }
  | { status: "invalid"; canEdit: false; reason: InvalidReason };

export interface CheckOptions {
  app: string;
  /** Your public key. Pass several while you change keys. */
  publicKey: string | readonly string[];
  /** This device's ID. Needed only for licenses that are locked to a device. */
  device?: string;
  /** Extra days after paid time ends. Default 7. Trials never get extra days. */
  graceDays?: number;
  /** The latest time this app has seen, in milliseconds. Used to notice a clock moved back. */
  lastSeen?: number;
  /** Current time. Only useful in tests. */
  now?: Date;
}

const invalid = (reason: InvalidReason): CheckResult => ({ status: "invalid", canEdit: false, reason });

function readPublicKey(key: string): Uint8Array {
  if (key.startsWith(PUBLIC_PREFIX)) {
    try {
      const bytes = fromBase64Url(key.slice(PUBLIC_PREFIX.length));
      if (bytes.length === 32) return bytes;
    } catch {
      // Reported below.
    }
  }
  throw new TypeError(`GraceKey: publicKey must be a key that starts with "${PUBLIC_PREFIX}"`);
}

function signatureMatches(signature: Uint8Array, message: Uint8Array, keys: Uint8Array[]): boolean {
  return keys.some((key) => {
    try {
      return ed25519.verify(signature, message, key, { zip215: false });
    } catch {
      return false;
    }
  });
}

/**
 * Checks a license. Needs no internet.
 * A bad license returns `invalid`. It throws only when your own settings are wrong.
 */
export function checkLicense(text: string | null | undefined, options: CheckOptions): CheckResult {
  const { app, device, graceDays = 7, now = new Date() } = options;
  if (!app) throw new TypeError("GraceKey: app is required");
  if (!Number.isInteger(graceDays) || graceDays < 0) {
    throw new TypeError("GraceKey: graceDays must be 0 or a positive whole number");
  }
  const keyList = typeof options.publicKey === "string" ? [options.publicKey] : options.publicKey;
  if (!keyList?.length) throw new TypeError("GraceKey: publicKey is required");
  const keys = keyList.map(readPublicKey);

  // Chat apps and emails often add spaces or line breaks to long text.
  const compact = (text ?? "").replace(/\s+/g, "");
  if (!compact) return invalid("missing");

  const parts = compact.split(".");
  if (parts.length !== 3) return invalid("malformed");
  const [header, body, signature] = parts as [string, string, string];

  let license: License | null;
  let signatureBytes: Uint8Array;
  try {
    const { alg } = JSON.parse(bytesToUtf8(fromBase64Url(header))) as { alg?: unknown };
    if (alg !== "EdDSA") return invalid("malformed");
    signatureBytes = fromBase64Url(signature);
    license = parseLicense(JSON.parse(bytesToUtf8(fromBase64Url(body))));
  } catch {
    return invalid("malformed");
  }
  if (!signatureMatches(signatureBytes, utf8ToBytes(`${header}.${body}`), keys)) return invalid("bad_signature");
  if (!license) return invalid("malformed");
  if (license.app !== app) return invalid("wrong_app");
  if (license.device !== undefined && license.device !== device) return invalid("wrong_device");

  const seen = Number.isFinite(options.lastSeen) ? options.lastSeen! : 0;
  const latestKnown = Math.max(license.issuedAt * 1000, seen);
  // One day of tolerance covers time zones and small clock errors.
  if (now.getTime() < latestKnown - DAY_MS) {
    return { status: "clock_changed", canEdit: false, license, daysLeft: 0 };
  }

  const daysLeft = dayNumber(license.endsOn)! - localDayNumber(now);
  if (daysLeft >= 0) return { status: "active", canEdit: true, license, daysLeft };
  const extraLeft = daysLeft + (license.type === "paid" ? graceDays : 0);
  if (extraLeft >= 0) return { status: "grace", canEdit: true, license, daysLeft: extraLeft };
  return { status: "ended", canEdit: false, license, daysLeft: 0 };
}
