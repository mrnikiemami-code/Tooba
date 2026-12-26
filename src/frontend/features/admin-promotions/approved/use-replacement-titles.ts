"use client";

import { useEffect, useState } from "react";
import { readExactOfferReferences } from "../api/campaign-reference-admission.ts";
import { bundleReferenceIdentity, loadBundleReferenceRevisions, type PromotionReferenceRequest } from "../api/condition-reference-api.ts";

type Gift = {
  rowKind: string; referenceOfferId: string;
  bundleId: string | null; bundleRevision: number | null;
};
type Pair = { original: Gift | null; proposed: Gift | null };
type Proposal = Pair & {
  originalRowKind: string; originalReferenceOfferId: string; originalBundleId: string | null; originalBundleRevision: number | null;
  proposedRowKind: string; proposedReferenceOfferId: string; proposedBundleId: string | null; proposedBundleRevision: number | null;
};

export function giftSides(p: Proposal): [Gift, Gift] {
  return [
    p.original ?? { rowKind: p.originalRowKind, referenceOfferId: p.originalReferenceOfferId,
      bundleId: p.originalBundleId, bundleRevision: p.originalBundleRevision },
    p.proposed ?? { rowKind: p.proposedRowKind, referenceOfferId: p.proposedReferenceOfferId,
      bundleId: p.proposedBundleId, bundleRevision: p.proposedBundleRevision },
  ];
}

function keyOf(row: Gift) {
  return row.rowKind === "bundle" ? bundleReferenceIdentity(row.bundleId, row.bundleRevision)
    : row.rowKind === "offer" ? row.referenceOfferId.toLowerCase() : "";
}

export type GiftTitle = (row: Gift) => string;
type Result = { identity: string; request: PromotionReferenceRequest; names: Map<string, string> };

export function useReplacementTitles(
  request: PromotionReferenceRequest, scope: string, culture: string, unavailable: string,
  rows: readonly Gift[], proposals: readonly Proposal[], pairs: readonly (Pair | null | undefined)[],
  sellerId?: string,
): GiftTitle {
  const all = [...rows, ...proposals.flatMap(giftSides)];
  for (const pair of pairs) {
    if (pair?.original) all.push(pair.original);
    if (pair?.proposed) all.push(pair.proposed);
  }
  const keys = [...new Set(all.map(keyOf).filter(Boolean))].sort().join(",");
  const identity = JSON.stringify([scope, sellerId, culture, keys]);
  const [result, setResult] = useState<Result | null>(null);
  useEffect(() => {
    if (!keys) return;
    const controller = new AbortController();
    const read: PromotionReferenceRequest = (path, init) => request(path, { ...init, signal: controller.signal });
    const lane = sellerId === undefined ? "admin" : "seller";
    const ids = keys.split(",");
    const offers = ids.filter(id => !id.includes("@"));
    const bundles = ids.filter(id => id.includes("@"));
    void Promise.all([
      readExactOfferReferences(offers, "gift", read, lane, sellerId).catch(() => []),
      loadBundleReferenceRevisions(bundles, read, lane, sellerId).catch(() => []),
    ]).then(([items, versions]) => {
      if (controller.signal.aborted) return;
      const names = new Map<string, string>();
      for (const row of items) {
        const title = [row.offer?.productTitle, row.offer?.variantLabel].filter(Boolean).join(" · ") || row.label;
        if (title && title.toLowerCase() !== row.id.toLowerCase()) names.set(row.id.toLowerCase(), title);
      }
      for (const row of versions) {
        const key = bundleReferenceIdentity(row.id, row.bundle?.bundleRevision);
        if (key && row.label && row.label.toLowerCase() !== row.id.toLowerCase())
          names.set(key, row.label + " · v" + row.bundle?.bundleRevision);
      }
      setResult({ identity, request, names });
    });
    return () => controller.abort();
  }, [identity, keys, request, sellerId]);
  return row => result?.identity === identity && result.request === request
    ? result.names.get(keyOf(row)) ?? unavailable : unavailable;
}
