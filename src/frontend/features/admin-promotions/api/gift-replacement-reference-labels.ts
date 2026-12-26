/** Presentation-only reference names. Frozen economic identities and fingerprints are never modified. */
import {
  bundleReferenceIdentity, loadBundleReferenceRevisions, mapPromotionReferencePage,
  PROMOTION_REFERENCE_PAGE_SIZE, type PromotionReferenceRequest,
} from "./condition-reference-api.ts";

export type GiftReferenceIdentity = {
  rowKind: string; referenceOfferId: string; bundleId: string | null; bundleRevision: number | null;
};
const guid = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;
export function giftReferenceKey(row: GiftReferenceIdentity | null | undefined): string {
  if (!row) return "";
  if (row.rowKind === "bundle") {
    const key = bundleReferenceIdentity(row.bundleId, row.bundleRevision);
    return key ? "bundle:" + key : "";
  }
  return row.rowKind === "offer" && guid.test(row.referenceOfferId) ? "offer:" + row.referenceOfferId.toLowerCase() : "";
}

export function giftReferenceLabel(row: GiftReferenceIdentity | null | undefined, names: Readonly<Record<string, string>>,
  unavailable: string, culture: string, versionLabel: string): string {
  const name = names[giftReferenceKey(row)] || unavailable;
  return row?.rowKind === "bundle" && typeof row.bundleRevision === "number" && Number.isSafeInteger(row.bundleRevision) && row.bundleRevision > 0
    ? name + " · " + versionLabel + " " + new Intl.NumberFormat(culture).format(row.bundleRevision)
    : name;
}

/** Resolve bounded, distinct IDs through their authenticated owner routes; no per-row requests or latest-bundle substitution. */
export async function readGiftReplacementNames(keys: readonly string[], request: PromotionReferenceRequest,
  lane: "admin" | "seller", sellerId?: string): Promise<Record<string, string>> {
  if (lane === "seller" && !sellerId) return {};
  const distinct = [...new Set(keys)];
  const offers = distinct.filter(key => key.startsWith("offer:")).map(key => key.slice(6));
  const bundles = distinct.filter(key => key.startsWith("bundle:")).map(key => key.slice(7));
  const names: Record<string, string> = {};
  const jobs: Promise<void>[] = [];
  for (let i = 0; i < offers.length; i += PROMOTION_REFERENCE_PAGE_SIZE) {
    const ids = offers.slice(i, i + PROMOTION_REFERENCE_PAGE_SIZE);
    jobs.push((async () => {
      const params = new URLSearchParams();
      ids.forEach(id => params.append("includeId", id));
      const response = await request("/v1/" + lane + "/offers/references?" + params, { cache: "no-store" });
      if (!response.ok) return;
      const page = mapPromotionReferencePage(await response.json(), true);
      if (page.total !== page.rows.length || page.rows.some(row => !ids.includes(row.id.toLowerCase())
          || (lane === "seller" && row.price?.sellerId.toLowerCase() !== sellerId!.toLowerCase()))) return;
      for (const row of page.rows) {
        const label = [row.offer?.productTitle, row.offer?.variantLabel].filter(part => part && !guid.test(part)).join(" · ");
        if (label && row.source === "reference") names["offer:" + row.id.toLowerCase()] = label;
      }
    })().catch(() => undefined));
  }
  for (let i = 0; i < bundles.length; i += PROMOTION_REFERENCE_PAGE_SIZE) {
    const ids = bundles.slice(i, i + PROMOTION_REFERENCE_PAGE_SIZE);
    jobs.push((async () => {
      for (const row of await loadBundleReferenceRevisions(ids, request, lane, sellerId)) {
        const key = bundleReferenceIdentity(row.id, row.bundle?.bundleRevision);
        if (key && row.label && !guid.test(row.label) && row.source === "reference") names["bundle:" + key] = row.label;
      }
    })().catch(() => undefined));
  }
  await Promise.all(jobs);
  return names;
}
