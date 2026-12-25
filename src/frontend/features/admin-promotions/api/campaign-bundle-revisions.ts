/** Exact paid bundle identity. A catalog ID alone is not a commercial scope key. */
export type CampaignBundleRevisionKey = { bundleId: string; bundleRevision: number };
export type CampaignBundleRevisionOperands = { keys: CampaignBundleRevisionKey[] };
const guid = (value: unknown): value is string => typeof value === "string"
  && /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(value)
  && value !== "00000000-0000-0000-0000-000000000000";
const record = (value: unknown): Record<string, unknown> | null => value && typeof value === "object" && !Array.isArray(value)
  ? value as Record<string, unknown> : null;
export const bundleRevisionKey = (key: CampaignBundleRevisionKey): string => key.bundleId.toLowerCase() + "@" + key.bundleRevision;
export function readBundleRevisionKey(value: unknown): CampaignBundleRevisionKey | null {
  const row = record(value);
  if (!row || !guid(row.bundleId) || typeof row.bundleRevision !== "number"
      || !Number.isSafeInteger(row.bundleRevision) || row.bundleRevision < 1) return null;
  return { bundleId: row.bundleId.toLowerCase(), bundleRevision: row.bundleRevision };
}
export function readBundleRevisionOperands(value: unknown): CampaignBundleRevisionOperands | null {
  const source = record(value);
  if (!source || !Array.isArray(source.keys) || source.keys.length < 1 || source.keys.length > 60) return null;
  const keys: CampaignBundleRevisionKey[] = [];
  for (const raw of source.keys) {
    const key = readBundleRevisionKey(raw);
    if (!key || keys.some(existing => bundleRevisionKey(existing) === bundleRevisionKey(key))) return null;
    keys.push(key);
  }
  return { keys };
}

/** Canonical ordered keys for scope request fingerprints. */
export type PaidBundleKey = CampaignBundleRevisionKey;
export function paidBundleIdentity(id: unknown, revision: unknown): string {
  const key = readBundleRevisionKey({ bundleId: id, bundleRevision: revision });
  return key ? bundleRevisionKey(key) : "";
}
export function parsePaidBundleKeys(raw: unknown): CampaignBundleRevisionKey[] | null {
  return readBundleRevisionOperands({ keys: raw })?.keys.sort((a, b) => a.bundleId.localeCompare(b.bundleId) || a.bundleRevision - b.bundleRevision) ?? null;
}
