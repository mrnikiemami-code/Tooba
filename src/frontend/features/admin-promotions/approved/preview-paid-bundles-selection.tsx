"use client";

import { useEffect, useRef, useState } from "react";
import { Button } from "../../../design-system";
import { useRegistryLocale } from "../../../lib/i18n/locale-context.tsx";
import { promotionPreviewMessagesFor } from "../../../lib/i18n/promotion-preview-messages.ts";
import { promotionReferenceMessagesFor } from "../../../lib/i18n/messages.ts";
import { CampaignCatalogReferencePicker } from "../components/campaign-catalog-reference-picker.tsx";
import { loadBundleReferenceRevisions, type PromotionReferenceRow } from "../api/condition-reference-api.ts";
import { paidBundleIdentity, parsePaidBundleKeys } from "../api/campaign-bundle-revisions.ts";
import { resolveItemScope } from "../api/item-scope-api.ts";
import { resolvePreviewSelectionScope } from "../index.ts";
import { itemScopeSpecFor } from "./preview-item-scope-resolution.ts";
import type { PreviewItemScope } from "./preview-model-item-scope.ts";
import { operationalLane, usePromotionPartnerRuntime } from "./partner-runtime-context.tsx";

/** Same Items selection, using the central authorized Catalog selector and exact current server proof. */
export function PreviewPaidBundlesSelection({ scope, currency, currencyReady = true, sellerId, onChange }: {
  scope: PreviewItemScope; currency: string; currencyReady?: boolean; sellerId?: string | null; onChange: (scope: PreviewItemScope) => void;
}) {
  const { locale } = useRegistryLocale();
  const m = promotionPreviewMessagesFor(locale.culture);
  const ref = promotionReferenceMessagesFor(locale.culture);
  const runtime = usePromotionPartnerRuntime();
  const lane = operationalLane(runtime);
  const request = runtime.kind === "operational" ? runtime.request : null;
  const ready = currencyReady && Boolean(currency);
  const keys = scope.bundleRevisions ?? [];
  const selected = keys.map(row => paidBundleIdentity(row.bundleId, row.bundleRevision));
  const selectionKey = JSON.stringify(selected);
  const contextKey = JSON.stringify([itemScopeSpecFor(scope), currency, sellerId, lane, locale.culture, ready]);
  const live = useRef({ contextKey, request });
  live.current = { contextKey, request };
  const [open, setOpen] = useState(false);
  const [busy, setBusy] = useState(false);
  const [failed, setFailed] = useState(false);
  const [labels, setLabels] = useState<{ key: string; request: typeof request; rows: PromotionReferenceRow[] } | null>(null);
  const read = useRef<AbortController | null>(null);
  useEffect(() => {
    setLabels(null);
    let active = true;
    if (request && ready && selected.length) {
      void loadBundleReferenceRevisions(selected, request, lane, sellerId ?? undefined).then(rows => {
        if (active) setLabels({ key: selectionKey, request, rows });
      }).catch(() => { if (active) setLabels(null); });
    }
    return () => { active = false; };
    // Exact revisions and actor request own the lookup.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [selectionKey, request, lane, sellerId, locale.culture, ready]);
  useEffect(() => {
    setOpen(false);
    setBusy(false);
    setFailed(false);
    return () => read.current?.abort();
  }, [contextKey, request]);
  const admit = async (rows: PromotionReferenceRow[]) => {
    if (!request || busy || !ready) return;
    const additions = rows.map(row => ({ bundleId: row.id, bundleRevision: row.bundle?.bundleRevision }));
    const union = new Map(keys.map(key => [paidBundleIdentity(key.bundleId, key.bundleRevision), key]));
    for (const row of additions) {
      const key = paidBundleIdentity(row.bundleId, row.bundleRevision);
      if (!key || row.bundleRevision === undefined) { setFailed(true); return; }
      union.set(key, { bundleId: row.bundleId, bundleRevision: row.bundleRevision });
    }
    const next = parsePaidBundleKeys([...union.values()]);
    if (!next) { setFailed(true); return; }
    const nextScope = { ...scope, bundleRevisions: next };
    setOpen(false); setBusy(true); setFailed(false);
    read.current?.abort();
    const controller = new AbortController();
    read.current = controller;
    const current = () => !controller.signal.aborted && live.current.contextKey === contextKey && live.current.request === request;
    try {
      const authority = await resolvePreviewSelectionScope(sellerId ?? null, lane);
      if (!authority || !current()) return;
      const result = await resolveItemScope(authority, { currency, locale: locale.culture, scope: itemScopeSpecFor(nextScope) }, { request, signal: controller.signal });
      if (!current()) return;
      if (result.status !== "valid" || result.bundlePrices?.length !== next.length) { setFailed(true); return; }
      onChange(nextScope);
    } catch { if (current()) setFailed(true); }
    finally { if (current()) setBusy(false); }
  };
  const visible = labels?.key === selectionKey && labels.request === request ? labels.rows : [];
  return <>
    <Button type="button" tone="secondary" className="min-h-10 border border-primary/50 bg-surface px-4 text-sm font-semibold text-foreground hover:border-primary"
      data-testid="items-select-bundle" disabled={!request || busy || keys.length >= 60 || !ready} onClick={() => { if (ready) setOpen(true); }}>
      {m.itemsSelectBundles} ({new Intl.NumberFormat(locale.culture).format(keys.length)})
    </Button>
    {busy ? <p role="status" className="basis-full text-xs text-muted">{m.itemsLoading}</p> : null}
    {failed ? <p role="alert" className="basis-full text-xs text-warning">{m.scopeUnavailable}</p> : null}
    {keys.length > 0 ? <ul className="basis-full space-y-1 text-sm" data-testid="items-paid-bundles">
      {keys.map(key => {
        const id = paidBundleIdentity(key.bundleId, key.bundleRevision);
        const name = visible.find(row => paidBundleIdentity(row.id, row.bundle?.bundleRevision) === id)?.label;
        const label = name && name.toLowerCase() !== key.bundleId.toLowerCase() ? name : m.scopeUnavailable;
        return <li key={id} className="flex flex-wrap items-center justify-between gap-2 rounded-lg border border-border p-2">
          <span>{label} · <bdi dir="ltr">v{key.bundleRevision}</bdi></span>
          <Button type="button" tone="ghost" disabled={busy || !ready} onClick={() => { if (ready) onChange({ ...scope, bundleRevisions: keys.filter(row => paidBundleIdentity(row.bundleId, row.bundleRevision) !== id) }); }}
            aria-label={ref.refClear + " " + label}>{ref.refClear}</Button>
        </li>;
      })}
    </ul> : null}
    {open && request && ready ? <CampaignCatalogReferencePicker kind="bundle" title={m.itemsSelectBundles} maximum={60 - keys.length}
      offerPurpose="sale" requiredCurrency={currency} requiredSellerId={sellerId ?? undefined}
      request={request} lane={lane} sellerId={sellerId ?? undefined} onClose={() => setOpen(false)} onConfirm={rows => { void admit(rows); }} /> : null}
  </>;
}
