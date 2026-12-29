// For your own computer or server. Never import this file in the app you give to customers.
import { ed25519 } from "@noble/curves/ed25519.js";
import { fromBase64Url, toBase64Url, utf8ToBytes } from "./encoding.js";
import { PRIVATE_PREFIX, PUBLIC_PREFIX, dayNumber, type License, type LicenseType } from "./license.js";

export interface KeyPair {
  /** Safe to put in your app. */
  publicKey: string;
  /** Secret. Anyone who has it can create licenses for your app. */
  privateKey: string;
}

export interface NewLicense {
  app: string;
  customer: string;
  type: LicenseType;
  /** Last full day, as YYYY-MM-DD. */
  endsOn: string;
  device?: string;
  /** Current time. Only useful in tests. */
  now?: Date;
}

function readPrivateKey(key: string): Uint8Array {
  if (typeof key === "string" && key.startsWith(PRIVATE_PREFIX)) {
    try {
      const bytes = fromBase64Url(key.slice(PRIVATE_PREFIX.length));
      if (bytes.length === 32) return bytes;
    } catch {
      // Reported below, without showing the key.
    }
  }
  throw new TypeError(`GraceKey: privateKey must be a key that starts with "${PRIVATE_PREFIX}"`);
}

export function createKeys(): KeyPair {
  const { secretKey, publicKey } = ed25519.keygen();
  return {
    publicKey: PUBLIC_PREFIX + toBase64Url(publicKey),
    privateKey: PRIVATE_PREFIX + toBase64Url(secretKey),
  };
}

export function publicKeyFrom(privateKey: string): string {
  return PUBLIC_PREFIX + toBase64Url(ed25519.getPublicKey(readPrivateKey(privateKey)));
}

/** Creates a signed license. The result is one line of text to send to your customer. */
export function createLicense(input: NewLicense, privateKey: string): string {
  const { app, customer, type, endsOn, device, now = new Date() } = input;
  if (!app) throw new TypeError("GraceKey: app is required");
  if (!customer) throw new TypeError("GraceKey: customer is required");
  if (type !== "trial" && type !== "paid") throw new TypeError('GraceKey: type must be "trial" or "paid"');
  if (dayNumber(endsOn) === null) throw new TypeError("GraceKey: endsOn must be a real date, as YYYY-MM-DD");
  if (device === "") throw new TypeError("GraceKey: device must not be empty. Leave it out to allow any device");

  const license: License = {
    app,
    customer,
    type,
    endsOn,
    issuedAt: Math.floor(now.getTime() / 1000),
    ...(device === undefined ? {} : { device }),
  };
  const part = (value: object) => toBase64Url(utf8ToBytes(JSON.stringify(value)));
  const message = `${part({ alg: "EdDSA", typ: "JWT" })}.${part(license)}`;
  return `${message}.${toBase64Url(ed25519.sign(utf8ToBytes(message), readPrivateKey(privateKey)))}`;
}
