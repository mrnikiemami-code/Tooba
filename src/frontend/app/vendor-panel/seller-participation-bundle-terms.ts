import { asNumber, asString, readProp } from "./seller-api.ts";
import type { SellerParticipationBenefit, SellerParticipationConditionNode, SellerParticipationSetPriceTarget } from "./seller-participation-api.ts";

export type SellerParticipationBundleKey = { bundleId: string; bundleRevision: number };
const guid = (v: unknown): v is string => typeof v === "string"
  && /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(v)
  && v !== "00000000-0000-0000-0000-000000000000";
const positive = (v: unknown): v is number => typeof v === "number" && Number.isSafeInteger(v) && v > 0;
const record = (v: unknown): Record<string, unknown> | null =>
  v && typeof v === "object" && !Array.isArray(v) ? v as Record<string, unknown> : null;
const keyOf = (key: SellerParticipationBundleKey) => key.bundleId.toLowerCase() + "@" + key.bundleRevision;

export function readBundleRevisionKeys(value: unknown): SellerParticipationBundleKey[] | null {
  const source = record(value);
  const rows = source && readProp(source, "keys", "Keys");
  if (!Array.isArray(rows) || rows.length < 1 || rows.length > 60) return null;
  const keys: SellerParticipationBundleKey[] = [];
  for (const value of rows) {
    const row = record(value);
    if (!row) return null;
    const bundleId = readProp(row, "bundleId", "BundleId");
    const bundleRevision = readProp(row, "bundleRevision", "BundleRevision");
    if (!guid(bundleId) || !positive(bundleRevision)) return null;
    const key = { bundleId: bundleId.toLowerCase(), bundleRevision };
    if (keys.some(existing => keyOf(existing) === keyOf(key))) return null;
    keys.push(key);
  }
  return keys;
}

/** Legacy Offer rows remain readable; typed rows cannot be silently treated as ordinary Offers. */
export function readSellerSetPriceTargets(value: unknown): SellerParticipationSetPriceTarget[] | null {
  if (value == null) return [];
  if (!Array.isArray(value)) return null;
  const mixed = value.some(v => { const r = record(v); return r !== null && readProp(r, "targetKind", "TargetKind") === "bundle"; });
  const rows: SellerParticipationSetPriceTarget[] = [];
  for (const v of value) {
    const row = record(v);
    if (!row) return null;
    const kind = readProp(row, "targetKind", "TargetKind");
    const offer = readProp(row, "offerId", "OfferId");
    const bundle = readProp(row, "bundleId", "BundleId");
    const revision = readProp(row, "bundleRevision", "BundleRevision");
    const id = readProp(row, "targetId", "TargetId");
    const price = readProp(row, "specialPriceMinor", "SpecialPriceMinor");
    const currency = readProp(row, "currency", "Currency");
    if (kind === "bundle") {
      if (offer != null || !guid(bundle) || !positive(revision) || !guid(id)
        || !positive(price) || typeof currency !== "string" || !/^[A-Z]{3}$/.test(currency)) return null;
      rows.push({ targetKind: "bundle", targetId: id.toLowerCase(), offerId: null,
        bundleId: bundle.toLowerCase(), bundleRevision: revision, specialPriceMinor: price, currency });
    } else {
      if ((kind != null && kind !== "offer") || bundle != null || revision != null
        || mixed && (!guid(id) || !guid(offer) || !positive(price)
          || typeof currency !== "string" || !/^[A-Z]{3}$/.test(currency))) return null;
      rows.push({ targetKind: "offer", targetId: asString(id), offerId: asString(offer),
        bundleId: null, bundleRevision: null, specialPriceMinor: asNumber(price), currency: asString(currency) });
    }
  }
  return rows;
}

/** Check that the seller sees exactly the frozen bundle membership and each corresponding price row. */
export function matchingBundleTerms(root: SellerParticipationConditionNode | null,
  benefits: readonly SellerParticipationBenefit[], currency: string): boolean {
  const leaves: SellerParticipationBundleKey[][] = [];
  function visit(node: SellerParticipationConditionNode): void {
    if (node.bundleRevisions) leaves.push(node.bundleRevisions);
    node.children.forEach(visit);
  }
  if (root) visit(root);
  const hasBundleRows = benefits.some(b => b.setPriceTargets.some(t => t.targetKind === "bundle"));
  if (leaves.length === 0) return !hasBundleRows;
  if (leaves.length !== 1 || !hasBundleRows) return false;
  const expected = new Set(leaves[0].map(keyOf));
  let count = 0;
  for (const b of benefits) {
    const rows = b.setPriceTargets;
    const bundles = rows.filter(t => t.targetKind === "bundle");
    if (b.setPriceScopeMode !== "items") {
      if (bundles.length > 0) return false;
      continue;
    }
    count++;
    if (b.family !== "set_price" || b.setPriceVariant !== "unit"
      || rows.length < 1 || rows.length > 60 || bundles.length !== expected.size
      || new Set(rows.map(t => t.targetId.toLowerCase())).size !== rows.length
      || rows.some(t => !guid(t.targetId) || t.currency !== currency || !positive(t.specialPriceMinor))) return false;
    const offers = rows.filter(t => t.targetKind === "offer");
    if (offers.some(t => !guid(t.offerId)) || new Set(offers.map(t => t.offerId!.toLowerCase())).size !== offers.length) return false;
    const exact = new Set(bundles.map(t => t.bundleId!.toLowerCase() + "@" + t.bundleRevision));
    if (exact.size !== expected.size || [...exact].some(k => !expected.has(k))) return false;
  }
  return count > 0;
}
