"use client";

import { useEffect, useState } from "react";
import type { PromotionReferenceRequest } from "../api/condition-reference-api.ts";
import { giftReferenceKey, giftReferenceLabel, readGiftReplacementNames } from "../api/gift-replacement-reference-labels.ts";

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

export type GiftTitle = (row: Gift) => string;
type Result = { identity: string; request: PromotionReferenceRequest; names: Record<string, string> };

export function useReplacementTitles(
  request: PromotionReferenceRequest, scope: string, culture: string, unavailable: string,
  rows: readonly Gift[], proposals: readonly Proposal[], pairs: readonly (Pair | null | undefined)[],
  versionLabel: string, sellerId?: string,
): GiftTitle {
  const all = [...rows, ...proposals.flatMap(giftSides)];
  for (const pair of pairs) {
    if (pair?.original) all.push(pair.original);
    if (pair?.proposed) all.push(pair.proposed);
  }
  const keys = [...new Set(all.map(giftReferenceKey).filter(Boolean))].sort().join(",");
  const identity = JSON.stringify([scope, sellerId, culture, keys]);
  const [result, setResult] = useState<Result | null>(null);
  useEffect(() => {
    if (!keys) return;
    const controller = new AbortController();
    const read: PromotionReferenceRequest = (path, init) => {
      const headers = new Headers(init.headers);
      headers.set("Accept-Language", culture);
      return request(path, { ...init, headers, signal: controller.signal });
    };
    const lane = sellerId === undefined ? "admin" : "seller";
    void readGiftReplacementNames(keys.split(","), read, lane, sellerId).then(names => {
      if (!controller.signal.aborted) setResult({ identity, request, names });
    });
    return () => controller.abort();
  }, [identity, keys, request, sellerId, culture]);
  return row => giftReferenceLabel(row, result?.identity === identity && result.request === request ? result.names : {},
    unavailable, culture, versionLabel);
}
