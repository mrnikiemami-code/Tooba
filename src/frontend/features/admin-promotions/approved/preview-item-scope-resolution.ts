"use client";

/** Client hook and payload mapping for the single server-side item-scope resolver (latest request wins). */
import { useEffect, useMemo, useRef, useState } from "react";
import type { PreviewCampaign, PreviewRule } from "./preview-model.ts";
import type { PreviewItemScope } from "./preview-model-item-scope.ts";
import type { SelectorGroup, SelectorNode } from "./preview-owner-conditions.ts";
import {
  ItemScopeRequestError, isItemScopeGuid, queryItemScopeSellerRoster, resolveItemScope,
  type ItemScopeResolveResult, type ItemScopeSelectorPayload, type ItemScopeSpecPayload,
} from "../index.ts";
import { resolvePreviewSelectionScope } from "../index.ts";
import { loadPromotionReferencePage } from "../index.ts";
import {
  createPartnerReferenceApi, currentPartnerSnapshot, isPartnerPartyId, partnerReferenceLabel,
  partnerResolveBatches, type PartnerRequestSnapshot,
} from "../api/partner-reference-api.ts";
import { usePromotionPartnerRuntime } from "./partner-runtime-context.tsx";
import type { ParticipationRosterQuery } from "./preview-funding-participation.tsx";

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

/**
 * Builds the authoritative, server-paged seller roster reader for the authored scope. The owning
 * module resolves the exact distinct eligible population and owns the total; search is a server-side
 * name predicate so it reaches sellers beyond the first page. Returns undefined when there is no
 * enumerable live scope (no external consent, or a fixture identity that cannot authorize a read) —
 * the viewer then falls back to an explicit incomplete-scope error rather than a truncated list.
 */
export function buildParticipationRosterQuery(
  spec: ItemScopeSpecPayload,
  currency: string,
  locale: string,
  sellerPreviewId?: string | null,
): ParticipationRosterQuery | undefined {
  if (spec.mode === "none") return undefined;
  return async ({ search, page, pageSize }) => {
    void pageSize; // the owning module fixes the roster page size (8 rows)
    const scope = await resolvePreviewSelectionScope(sellerPreviewId ?? null);
    if (!scope) throw new ItemScopeRequestError(0, "scope-unavailable");
    const result = await queryItemScopeSellerRoster(scope, {
      currency, locale, scope: spec, search: search || undefined, page,
    });
    if (result.status !== "valid") throw new ItemScopeRequestError(0, result.status);
    return {
      rows: result.rows.map((row) => ({ sellerId: row.sellerId, displayName: row.displayName, roles: row.roles })),
      total: result.totalCount,
    };
  };
}

export function useCampaignItemScopeResolutions(
  campaign: PreviewCampaign,
  currency: string,
  locale: string,
  sellerPreviewId?: string | null,
  retryToken = 0,
): { legacy: boolean; byRuleId: ScopeResolutionMap } {
  const rules = Array.isArray(campaign.rules) ? campaign.rules : null;
  type Entry = { key: string; state: ItemScopeResolutionState };
  const requests = (rules ?? []).map(rule => {
    const spec = itemScopeSpecForRule(rule);
    const direct = spec.direct;
    const emptyDirect = spec.mode === "direct" && !((direct?.offerIds?.length ?? 0) + (direct?.productIds?.length ?? 0) + (direct?.variantIds?.length ?? 0)
      + (direct?.offerSet?.memberCount ?? 0) + (direct?.productSet?.memberCount ?? 0) + (direct?.variantSet?.memberCount ?? 0));
    // The retry token is part of the request identity so a user-initiated retry re-issues the read
    // for an otherwise unchanged spec (a failed request is never silently stuck).
    return { id: rule.id, spec, configured: spec.mode !== "none" && !emptyDirect,
      key: JSON.stringify({ spec, currency, locale, seller: sellerPreviewId ?? null, retry: retryToken }) };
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
      next[row.id] = !row.configured ? { key: row.key, state: { status: "unconfigured" } }
        : old?.key === row.key && old.state.status === "ready" ? old
        : { key: row.key, state: { status: "loading" } };
    }
    cache.current = next;
    setEntries(next);
    const pending = requests.filter(row => next[row.id]?.state.status === "loading");
    if (!pending.length) return () => { alive = false; controller.abort(); };
    const publish = (id: string, key: string, state: ItemScopeResolutionState) => {
      if (!alive || cache.current[id]?.key !== key) return;
      cache.current = { ...cache.current, [id]: { key, state } };
      setEntries(cache.current);
    };
    const timer = window.setTimeout(() => {
      void (async () => {
        try {
          const scope = await resolvePreviewSelectionScope(sellerPreviewId ?? null);
          if (!alive) return;
          if (!scope) { for (const row of pending) publish(row.id, row.key, { status: "unavailable" }); return; }
          await Promise.all(pending.map(async row => {
            try {
              const result = await resolveItemScope(scope, { currency, locale, scope: row.spec }, { signal: controller.signal });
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
  }, [specsKey]);
  const byRuleId = useMemo<ScopeResolutionMap>(() => {
    const result: ScopeResolutionMap = {};
    for (const row of requests) {
      const entry = entries[row.id];
      result[row.id] = entry?.key === row.key ? entry.state : { status: row.configured ? "loading" : "unconfigured" };
    }
    return result;
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [entries, specsKey]);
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
  const spec = itemScopeSpecFor(scope);
  const key = JSON.stringify({ spec, currency, locale, seller: sellerPreviewId ?? null, price });
  const [state, setState] = useState<PriceEligibilityState>({ status: "idle" });
  const sequence = useRef(0);
  useEffect(() => {
    const id = ++sequence.current;
    if (!enabled || spec.mode === "none" || !Number.isSafeInteger(price) || price <= 0) {
      setState({ status: "idle" });
      return;
    }
    const controller = new AbortController();
    setState({ status: "loading" });
    const timer = window.setTimeout(() => {
      void (async () => {
        const scopeRef = await resolvePreviewSelectionScope(sellerPreviewId ?? null);
        if (id !== sequence.current) return;
        if (!scopeRef) { setState({ status: "unavailable" }); return; }
        try {
          const result = await resolveItemScope(scopeRef, {
            currency, locale, scope: spec, strictlyAbovePrice: price,
          }, { signal: controller.signal });
          if (id !== sequence.current) return;
          setState({
            status: "ready",
            resolution: result,
            eligible: result.eligibleOfferCount ?? 0,
            ineligible: result.ineligibleOfferCount ?? 0,
          });
        } catch {
          if (id !== sequence.current) return;
          setState({ status: "unavailable" });
        }
      })();
    }, 250);
    return () => { controller.abort(); window.clearTimeout(timer); };
    // Serialized key owns the request identity.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [key, enabled]);
  return state;
}

/** Client validation of SetPrice value eligibility; returns a central issue code or null. */
export async function checkSetPriceEligibility(
  scope: PreviewItemScope | undefined | null,
  currency: string,
  locale: string,
  sellerPreviewId: string | null | undefined,
  price: number,
): Promise<{ ok: boolean; code: string }> {
  if (specModeNone(scope)) return { ok: false, code: "scope-missing" };
  if (!Number.isSafeInteger(price) || price <= 0) return { ok: false, code: "setprice-price-invalid" };
  const scopeRef = await resolvePreviewSelectionScope(sellerPreviewId ?? null);
  if (!scopeRef) return { ok: false, code: "scope-unavailable" };
  try {
    const result = await resolveItemScope(scopeRef, {
      currency, locale, scope: itemScopeSpecFor(scope), strictlyAbovePrice: price,
    });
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
  // Only real seller references are queryable: the reference endpoint keys on a seller GUID and rejects
  // fixture ids with a 500. Fixture sellers already resolve from their local labels, so they are skipped.
  // The key includes culture so a locale switch re-resolves the localized name; the sequence guard makes
  // the latest request win so a slow earlier response cannot overwrite a newer one.
  const key = [...new Set(sellerIds)].filter(id => isItemScopeGuid(id)).slice(0, 20).join(",");
  const [names, setNames] = useState<Record<string, string>>({});
  const sequence = useRef(0);
  useEffect(() => {
    const requestId = ++sequence.current;
    const ids = key ? key.split(",") : [];
    if (ids.length === 0) { setNames({}); return; }
    let alive = true;
    void loadPromotionReferencePage("seller", "", 1, ids).then(page => {
      if (!alive || requestId !== sequence.current) return;
      const next: Record<string, string> = {};
      for (const row of page.rows) next[row.id] = row.label;
      setNames(next);
    }).catch(() => { if (alive && requestId === sequence.current) setNames({}); });
    return () => { alive = false; };
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [key, culture]);
  return names;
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
  const idsKey = [...new Set(partnerIds.filter(isPartnerPartyId).map(id => id.toLowerCase()))].join(",");
  const scopeKey = JSON.stringify([idsKey, culture ?? ""]);
  const [snapshot, setSnapshot] = useState<PartnerRequestSnapshot<Record<string, string>> | null>(null);
  useEffect(() => {
    if (!request || !idsKey) { setSnapshot(null); return; }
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
  }, [idsKey, scopeKey, request]);
  // Render-time identity check: old names are hidden before effects run when the actor or ids change.
  return currentPartnerSnapshot(snapshot, request, scopeKey) ?? {};
}
