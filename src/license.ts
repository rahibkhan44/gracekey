export type LicenseType = "trial" | "paid";

/** What is inside a signed license. Anyone can read it, but only the private key can create it. */
export interface License {
  /** Your app's name. A license for one app is refused by another. */
  app: string;
  /** Who it is for: a name or your own customer number. */
  customer: string;
  type: LicenseType;
  /** Last full day of the trial or paid time, as YYYY-MM-DD. */
  endsOn: string;
  /** When the license was created, in seconds since 1970. */
  issuedAt: number;
  /** If set, the license only works on this device. */
  device?: string;
}

export const PUBLIC_PREFIX = "gk_public_";
export const PRIVATE_PREFIX = "gk_private_";
export const DAY_MS = 86_400_000;

/** Turns YYYY-MM-DD into a day number, or null if it is not a real date. */
export function dayNumber(date: string): number | null {
  const match = /^(\d{4})-(\d{2})-(\d{2})$/.exec(date);
  if (!match) return null;
  const ms = Date.UTC(Number(match[1]), Number(match[2]) - 1, Number(match[3]));
  // Date.UTC accepts 31 February and moves it to March, so compare it with the input.
  if (Number.isNaN(ms) || new Date(ms).toISOString().slice(0, 10) !== date) return null;
  return ms / DAY_MS;
}

/** The calendar day on this device, in its own time zone. */
export function localDayNumber(now: Date): number {
  return Date.UTC(now.getFullYear(), now.getMonth(), now.getDate()) / DAY_MS;
}

export function parseLicense(value: unknown): License | null {
  if (typeof value !== "object" || value === null) return null;
  const v = value as Record<string, unknown>;
  if (typeof v.app !== "string" || typeof v.customer !== "string") return null;
  if (v.type !== "trial" && v.type !== "paid") return null;
  if (typeof v.endsOn !== "string" || dayNumber(v.endsOn) === null) return null;
  if (typeof v.issuedAt !== "number" || !Number.isFinite(v.issuedAt)) return null;
  // A device that is present but malformed must be refused, not treated as "any device".
  if (v.device !== undefined && (typeof v.device !== "string" || v.device === "")) return null;
  return {
    app: v.app,
    customer: v.customer,
    type: v.type,
    endsOn: v.endsOn,
    issuedAt: v.issuedAt,
    ...(v.device === undefined ? {} : { device: v.device as string }),
  };
}
