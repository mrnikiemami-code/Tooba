"use client";

/** Client hook and payload mapping for the single server-side item-scope resolver (latest request wins). */
import { useEffect, useMemo, useRef, useState } from "react";
import type { PreviewCampaign, PreviewRule } from "./preview-model.ts";
import type { PreviewItemScope } from "./preview-model-item-scope.ts";
import type { SelectorGroup, SelectorNode } from "./preview-owner-conditions.ts";
import {
  ItemScopeRequestError, isItemScopeGuid, resolveItemScope,
  type ItemScopeResolveResult, type ItemScopeSelectorPayload, type ItemScopeSpecPayload,
} from "../index.ts";
import { resolvePreviewSelectionScope } from "../index.ts";
import { loadPromotionReferencePage } from "../index.ts";
import type { PromotionReferenceRequest } from "../api/condition-reference-api.ts";
import { loadSellerReferencePage } from "../api/seller-promotion-reference-api.ts";
import {
  createPartnerReferenceApi, currentPartnerSnapshot, isPartnerPartyId, partnerReferenceLabel,
  partnerResolveBatches, type PartnerRequestSnapshot,
} from "../api/partner-reference-api.ts";
import { operationalLane, usePromotionPartnerRuntime, type PromotionPartnerLane } from "./partner-runtime-context.tsx";
import { useApprovedCatalog } from "./catalog-context.tsx";

export type ItemScopeResolutionState =
  | { status: "unconfigured" }
  | { status: "loading" }
  | { status: "unavailable"; code?: string }
  | { status: "ready"; result: ItemScopeResolveResult };
export type ScopeResolutionMap = Record<string, ItemScopeResolutionState>;

function selectorNodePayload(node: SelectorNode): ItemScopeSelectorPayload {
  if (node.kind === "group") {
    return { kind: "group", operator: node.operator, children: node.children.map(selectorNodePayload) };
  }
  return {
    kind: "leaf",
    field: node.field,
    leafOperator: node.operator,
    refIds: node.refs.map(ref => ref.id).filter(Boolean),
    from: node.from || null,
    to: node.to || null,
    currency: node.currency?.id ?? null,
  };
}

export function selectorGroupPayload(group: SelectorGroup): ItemScopeSelectorPayload {
  return selectorNodePayload(group);
}

export function itemScopeSpecFor(scope: PreviewItemScope | undefined | null): ItemScopeSpecPayload {
  if (!scope) return { mode: "none" };
  const mode = scope.mode === "all" || scope.mode === "direct" || scope.mode === "dynamic" ? scope.mode : "none";
  if (mode === "direct") {
    const direct = scope.direct;
    const ref = (value: { selectionSetId: string; setRevision: number; memberCount: number } | null | undefined) =>
      value && isItemScopeGuid(value.selectionSetId) ? value : null;
    return {
      mode: "direct",
      direct: {
        offerIds: direct.offers.map(row => row.id).filter(isItemScopeGuid),
        productIds: direct.products.map(row => row.id).filter(isItemScopeGuid),
        variantIds: direct.variants.map(row => row.id).filter(isItemScopeGuid),
        offerSet: ref(direct.offerSet),
        productSet: ref(direct.productSet),
        variantSet: ref(direct.variantSet),
        ...(scope.bundleRevisions?.length ? { bundleRevisions: scope.bundleRevisions } : {}),
      },
    };
  }
  if (mode === "dynamic") {
    const empty = scope.dynamic.kind === "group" && scope.dynamic.children.length === 0;
    return { mode: "dynamic", dynamic: empty ? null : selectorGroupPayload(scope.dynamic) };
  }
  return { mode };
}

export function itemScopeSpecForRule(rule: Pick<PreviewRule, "itemScope">): ItemScopeSpecPayload {
  return itemScopeSpecFor(rule.itemScope);
}

export { buildParticipationRosterQuery } from "./preview-participation-roster-query.ts";

export function useCampaignItemScopeResolutions(
  campaign: PreviewCampaign,
  currency: string,
  locale: string,
  sellerPreviewId?: string | null,
  retryToken = 0,
  enabled = true,
): { legacy: boolean; byRuleId: ScopeResolutionMap } {
  const runtime = usePromotionPartnerRuntime();
  const catalog = useApprovedCatalog();
  const lane = operationalLane(runtime);
  const request = runtime.kind === "operational" ? runtime.request : catalog.operational ? null : undefined;
  const rules = Array.isArray(campaign.rules) ? campaign.rules : null;
  type Entry = { key: string; request: PromotionReferenceRequest | null | undefined; state: ItemScopeResolutionState };
  const requests = (rules ?? []).map(rule => {
    const spec = itemScopeSpecForRule(rule);
    const direct = spec.direct;
    const emptyDirect = spec.mode === "direct" && !((direct?.offerIds?.length ?? 0) + (direct?.productIds?.length ?? 0) + (direct?.variantIds?.length ?? 0)
      + (direct?.offerSet?.memberCount ?? 0) + (direct?.productSet?.memberCount ?? 0) + (direct?.variantSet?.memberCount ?? 0)
      + (direct?.bundleRevisions?.length ?? 0));
    // The retry token is part of the request identity so a user-initiated retry re-issues the read
    // for an otherwise unchanged spec (a failed request is never silently stuck).
    return { id: rule.id, spec, configured: spec.mode !== "none" && !emptyDirect,
      key: JSON.stringify({ spec, currency, locale, seller: sellerPreviewId ?? null, lane, retry: retryToken, enabled }) };
  });
  const specsKey = JSON.stringify(requests.map(row => [row.id, row.key]));
  const cache = useRef<Record<string, Entry>>({});
  const [entries, setEntries] = useState<Record<string, Entry>>({});
  useEffect(() => {
    const controller = new AbortController();
    let alive = true;
    const next: Record<string, Entry> = {};
    for (const row of requests) {
      const old = cache.current[row.id];
      next[row.id] = !row.configured ? { key: row.key, request, state: { status: "unconfigured" } }
        : !enabled ? { key: row.key, request, state: { status: "loading" } }
        : old?.key === row.key && old.request === request && old.state.status === "ready" ? old
        : { key: row.key, request, state: { status: "loading" } };
    }
    cache.current = next;
    setEntries(next);
    const pending = enabled ? requests.filter(row => next[row.id]?.state.status === "loading") : [];
    if (!pending.length) return () => { alive = false; controller.abort(); };
    const publish = (id: string, key: string, state: ItemScopeResolutionState) => {
      if (!alive || cache.current[id]?.key !== key || cache.current[id]?.request !== request) return;
      cache.current = { ...cache.current, [id]: { key, request, state } };
      setEntries(cache.current);
    };
    const timer = window.setTimeout(() => {
      void (async () => {
        try {
          if (request === null) { for (const row of pending) publish(row.id, row.key, { status: "unavailable" }); return; }
          const scope = await resolvePreviewSelectionScope(sellerPreviewId ?? null, lane);
          if (!alive) return;
          if (!scope) { for (const row of pending) publish(row.id, row.key, { status: "unavailable" }); return; }
          await Promise.all(pending.map(async row => {
            try {
              const result = await resolveItemScope(scope, { currency, locale, scope: row.spec }, { signal: controller.signal, request });
              publish(row.id, row.key, { status: "ready", result });
            } catch (error) {
              if (controller.signal.aborted) return;
              publish(row.id, row.key, { status: "unavailable", code: error instanceof ItemScopeRequestError ? error.code : undefined });
            }
          }));
        } catch {
          for (const row of pending) publish(row.id, row.key, { status: "unavailable" });
        }
      })();
    }, 150);
    return () => { alive = false; controller.abort(); window.clearTimeout(timer); };
    // The serialized commercial key, not reward values or render identities, owns the read.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [specsKey, request]);
  const byRuleId = useMemo<ScopeResolutionMap>(() => {
    const result: ScopeResolutionMap = {};
    for (const row of requests) {
      const entry = entries[row.id];
      result[row.id] = entry?.key === row.key && entry.request === request ? entry.state : { status: row.configured ? "loading" : "unconfigured" };
    }
    return result;
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [entries, specsKey, request]);
  return { legacy: rules === null, byRuleId };
}

export type PriceEligibilityState =
  | { status: "idle" }
  | { status: "loading" }
  | { status: "unavailable" }
  | { status: "ready"; eligible: number; ineligible: number; resolution: ItemScopeResolveResult };

/** Separate value-based price eligibility; never mutates the common Items scope. */
export function useSetPriceEligibility(
  scope: PreviewItemScope | undefined | null,
  currency: string,
  locale: string,
  sellerPreviewId: string | null | undefined,
  price: number,
  enabled: boolean,
): PriceEligibilityState {
  const runtime = usePromotionPartnerRuntime();
  const lane = operationalLane(runtime);
  const catalog = useApprovedCatalog();
  const request = runtime.kind === "operational" ? runtime.request : catalog.operational ? null : undefined;
  const spec = itemScopeSpecFor(scope);
  const key = JSON.stringify({ spec, currency, locale, seller: sellerPreviewId ?? null, lane, price });
  const [snapshot, setSnapshot] = useState<{ key: string; request: typeof request; state: PriceEligibilityState } | null>(null);
  const sequence = useRef(0);
  useEffect(() => {
    const id = ++sequence.current;
    const setState = (state: PriceEligibilityState) => setSnapshot({ key, request, state });
    if (!enabled || spec.mode === "none" || !Number.isSafeInteger(price) || price <= 0) {
      setState({ status: "idle" });
      return;
    }
    if (request === null) { setState({ status: "unavailable" }); return; }
    const controller = new AbortController();
    setState({ status: "loading" });
    const timer = window.setTimeout(() => {
      void (async () => {
        const scopeRef = await resolvePreviewSelectionScope(sellerPreviewId ?? null, lane);
        if (id !== sequence.current || controller.signal.aborted) return;
        if (!scopeRef) { setState({ status: "unavailable" }); return; }
        try {
          const result = await resolveItemScope(scopeRef, {
            currency, locale, scope: spec, strictlyAbovePrice: price,
          }, { signal: controller.signal, request });
          if (id !== sequence.current || controller.signal.aborted) return;
          setState({
            status: "ready",
            resolution: result,
            eligible: result.eligibleOfferCount ?? 0,
            ineligible: result.ineligibleOfferCount ?? 0,
          });
        } catch {
          if (id !== sequence.current || controller.signal.aborted) return;
          setState({ status: "unavailable" });
        }
      })();
    }, 250);
    return () => { controller.abort(); window.clearTimeout(timer); };
    // Serialized key owns the request identity.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [key, enabled, request]);
  return !enabled ? { status: "idle" } : request === null ? { status: "unavailable" } : snapshot?.key === key && snapshot.request === request ? snapshot.state : { status: "loading" };
}

/** Client validation of SetPrice value eligibility; returns a central issue code or null. */
export async function checkSetPriceEligibility(
  scope: PreviewItemScope | undefined | null,
  currency: string,
  locale: string,
  sellerPreviewId: string | null | undefined,
  price: number,
  options: { request?: PromotionReferenceRequest | null; lane?: PromotionPartnerLane } = {},
): Promise<{ ok: boolean; code: string }> {
  if (options.request === null || (options.lane === "seller" && !options.request)) return { ok: false, code: "scope-unavailable" };
  if (specModeNone(scope)) return { ok: false, code: "scope-missing" };
  if (!Number.isSafeInteger(price) || price <= 0) return { ok: false, code: "setprice-price-invalid" };
  const scopeRef = await resolvePreviewSelectionScope(sellerPreviewId ?? null, options.lane ?? "admin");
  if (!scopeRef) return { ok: false, code: "scope-unavailable" };
  try {
    const result = await resolveItemScope(scopeRef, {
      currency, locale, scope: itemScopeSpecFor(scope), strictlyAbovePrice: price,
    }, { request: options.request });
    if (result.status !== "valid") return { ok: false, code: "scope-invalid-reference" };
    if ((result.eligibleOfferCount ?? 0) <= 0) return { ok: false, code: "setprice-no-eligible-offers" };
    return { ok: true, code: "" };
  } catch {
    return { ok: false, code: "scope-unavailable" };
  }
}

function specModeNone(scope: PreviewItemScope | undefined | null): boolean {
  return !scope || scope.mode === "none";
}

/** Resolves real display names for bounded seller candidate ids; never invents a fake name. */
export function useSellerDisplayNames(sellerIds: readonly string[], culture?: string): Record<string, string> {
  const runtime = usePromotionPartnerRuntime();
  const request = runtime.kind === "operational" ? runtime.request : null;
  const lane = operationalLane(runtime);
  const sellerId = runtime.kind === "operational" ? runtime.sellerId ?? undefined : undefined;
  const idsKey = [...new Set(sellerIds.filter(isItemScopeGuid).map(id => id.toLowerCase()))].join(",");
  const key = JSON.stringify([idsKey, culture ?? "", lane, sellerId]);
  const [snapshot, setSnapshot] = useState<{ request: NonNullable<typeof request>; key: string; value: Record<string, string> } | null>(null);
  useEffect(() => {
    if (!request || !idsKey) { setSnapshot(null); return; }
    if (lane === "seller" && !sellerId) { setSnapshot(null); return; }
    let alive = true;
    const batches = partnerResolveBatches(idsKey.split(","));
    const load = Promise.all(batches.map(ids => lane === "seller"
      ? loadSellerReferencePage("seller", "", 1, ids, "gift", request, { sellerId })
      : loadPromotionReferencePage("seller", "", 1, ids, "gift", request)));
    void load.then(pages => {
      if (!alive) return;
      const value: Record<string, string> = {};
      for (const page of pages) {
        for (const row of page.rows) value[row.id.toLowerCase()] = row.label;
      }
      setSnapshot({ request, key, value });
    }).catch(() => { if (alive) setSnapshot(null); });
    return () => { alive = false; };
  }, [request, idsKey, key, lane, sellerId]);
  return snapshot && snapshot.request === request && snapshot.key === key ? snapshot.value : {};
}

/**
 * Resolves real code — name display labels for bounded partner party ids via the authoritative
 * server registry. Returns an empty map in the design preview (no server transport), where partner
 * identity stays on the sample directory. In the operational workspace a real registry GUID is
 * resolved to `code — name`; an id the server does not return silently resolves to nothing and is
 * left for the caller's existing unknown-party fallback. Every distinct real GUID is resolved — the
 * reference endpoint accepts at most `PARTNER_REFERENCE_PAGE_SIZE` ids per call, so a longer selection
 * is split into batches and merged. Latest request wins so a slow earlier response cannot overwrite a
 * newer one.
 */
export function usePartnerDisplayNames(partnerIds: readonly string[], culture?: string): Record<string, string> {
  const runtime = usePromotionPartnerRuntime();
  const request = runtime.kind === "operational" ? runtime.request : null;
  const lane = operationalLane(runtime);
  const idsKey = [...new Set(partnerIds.filter(isPartnerPartyId).map(id => id.toLowerCase()))].join(",");
  const scopeKey = JSON.stringify([idsKey, culture ?? ""]);
  const [snapshot, setSnapshot] = useState<PartnerRequestSnapshot<Record<string, string>> | null>(null);
  useEffect(() => {
    // The partner registry is an administrator surface; a seller lane never calls it.
    if (!request || !idsKey || lane === "seller") { setSnapshot(null); return; }
    let alive = true;
    const api = createPartnerReferenceApi(request);
    const batches = partnerResolveBatches(idsKey.split(","));
    void Promise.all(batches.map(batch => api.resolve(batch))).then(results => {
      if (!alive) return;
      const names: Record<string, string> = {};
      for (const rows of results) for (const row of rows) names[row.partyId] = partnerReferenceLabel(row);
      setSnapshot({ request, key: scopeKey, value: names });
    }).catch(() => { if (alive) setSnapshot(null); });
    return () => { alive = false; };
  }, [idsKey, scopeKey, request, lane]);
  // Render-time identity check: old names are hidden before effects run when the actor or ids change.
  return lane === "seller" ? {} : currentPartnerSnapshot(snapshot, request, scopeKey) ?? {};
}
