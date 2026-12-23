/** Deterministic, synchronous GUID derivation for server identity of preview-authored nodes. */

const hex = "0123456789abcdef";
const separator = String.fromCharCode(1);

function block(text: string, salt: number): number {
  let hash = (0x811c9dc5 ^ salt) >>> 0;
  for (let i = 0; i < text.length; i += 1) {
    hash ^= text.charCodeAt(i);
    hash = Math.imul(hash, 0x01000193) >>> 0;
  }
  return (hash ^ Math.imul((salt + 1) >>> 0, 0x9e3779b1)) >>> 0;
}

export function isGuid(value: unknown): value is string {
  return typeof value === "string"
    && /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(value)
    && value !== "00000000-0000-0000-0000-000000000000";
}

/** Maps a stable preview identity to one stable non-empty lowercase GUID. */
export function deterministicGuid(...parts: readonly (string | number | null | undefined)[]): string {
  const key = parts.map((part) => (part == null ? "" : String(part))).join(separator);
  let raw = "";
  for (let i = 0; i < 4; i += 1) raw += block(key, i).toString(16).padStart(8, "0");
  const chars = raw.split("");
  chars[12] = "4";
  chars[16] = hex[(parseInt(chars[16]!, 16) & 0x3) | 0x8]!;
  let guid = `${chars.slice(0, 8).join("")}-${chars.slice(8, 12).join("")}-${chars.slice(12, 16).join("")}-${chars.slice(16, 20).join("")}-${chars.slice(20, 32).join("")}`;
  if (guid === "00000000-0000-0000-0000-000000000000") guid = "00000000-0000-4000-8000-000000000001";
  return guid;
}
