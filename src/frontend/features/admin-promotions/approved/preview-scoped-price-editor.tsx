"use client";
import { useApprovedCatalog } from "./catalog-context.tsx";
import { useEffect, useState } from "react";
import { Button, Field, MessageBox, MoneyInput } from "../../../design-system";
import { formatMoneyInput } from "../../../lib/i18n/money-input.ts";
import { useRegistryLocale } from "../../../lib/i18n/locale-context.tsx";
import { promotionPreviewMessagesFor, promotionPreviewText } from "../../../lib/i18n/promotion-preview-messages.ts";
import { promotionPreviewOwnerText } from "../../../lib/i18n/promotion-preview-owner-messages.ts";
import { resolveRegistryFixtureLabel } from "../../../lib/i18n/registry-locale-model.ts";
import type { PreviewReward } from "./preview-model-rewards.ts";
import type { PreviewItemScope } from "./preview-model-item-scope.ts";
import type { ItemScopeResolutionState } from "./preview-item-scope-resolution.ts";
import { previewBundleDefinition } from "./preview-model-set-price.ts";
import { scopedBundlesSupported, scopedPriceAvailable, scopedPriceDraft, scopedPriceKey, scopedPriceValid, scopedRewardPriceMap, scopedPriceMinor, scopedPriceMajorToken, scopedPriceInputMajor, type ScopedPriceRow } from "./preview-scoped-price-model.ts";
import { readScopedPriceRows, scopedPriceScopeKey } from "./preview-scoped-price-data.ts";
import { operationalLane, usePromotionPartnerRuntime } from "./partner-runtime-context.tsx";

const PAGE_SIZE = 20;
type Loaded = { request?: import("../api/condition-reference-api.ts").PromotionReferenceRequest | null; key: string; rows: ScopedPriceRow[] | null; failed: boolean };
export function PreviewScopedPriceEditor({ reward, scope, scopeState, currency, currencyLabel, decimalPlaces = 0, currencyScaleReady = false, sellerId, onChange, onInvalidChange }: {
  reward: PreviewReward; scope?: PreviewItemScope; scopeState?: ItemScopeResolutionState; currency: string; currencyLabel: string;
  decimalPlaces?: number; currencyScaleReady?: boolean; sellerId?: string | null; onChange: (reward: PreviewReward) => void; onInvalidChange?: (invalid: boolean) => void;
}) {
  const { PREVIEW_SELLERS, operational } = useApprovedCatalog();
  const registry = useRegistryLocale();
  const runtime = usePromotionPartnerRuntime();
  const lane = operationalLane(runtime);
  const request = runtime.kind === "operational" ? runtime.request : operational ? null : undefined;
  const m = promotionPreviewMessagesFor(registry.locale.culture);
  const fmt = new Intl.NumberFormat(registry.locale.culture);
  const scopeKey = scopedPriceScopeKey(scope, currency, sellerId);
  const bundlesSupported = scopedBundlesSupported(scope, !operational);
  const scaleAvailable = currencyScaleReady && Boolean(currency) && scopedPriceMinor("0", decimalPlaces) !== null;
  const available = scaleAvailable && scopedPriceAvailable(scope, scopeState, !operational);
  const fingerprint = scopeState?.status === "ready" ? scopeState.result.fingerprint : "";
  const loadKey = JSON.stringify([scopeKey, fingerprint, registry.locale.culture, operational, lane, decimalPlaces, scaleAvailable]);
  const [loaded, setLoaded] = useState<Loaded>({ key: "", rows: null, failed: false });
  const [groupPrice, setGroupPrice] = useState<number | null>(null);
  const [page, setPage] = useState(0);
  const [feedback, setFeedback] = useState<string | null>(null);
  const [groupInvalid, setGroupInvalid] = useState<string | null>(null);
  const [rowInvalid, setRowInvalid] = useState<Record<string, string>>({});
  useEffect(() => {
    onInvalidChange?.(groupInvalid !== null || Object.keys(rowInvalid).length > 0);
  }, [groupInvalid, rowInvalid, onInvalidChange]);
  useEffect(() => {
    setGroupInvalid(null);
    setRowInvalid({});
    setPage(0);
  }, [loadKey]);
  useEffect(() => {
    if (!available || request === null) return;
    const controller = new AbortController();
    let alive = true;
    void readScopedPriceRows(scope, currency, registry.locale.culture, sellerId, { state: scopeState, signal: controller.signal, allowPreviewBundles: !operational, decimalPlaces, request, lane }).then(rows => {
      if (alive) setLoaded({ request, key: loadKey, rows, failed: false });
    }).catch(() => {
      if (alive) setLoaded({ request, key: loadKey, rows: null, failed: true });
    });
    return () => { alive = false; controller.abort(); };
    // Only commercial scope identity and culture control the read; price keystrokes and paging never reload rows.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [loadKey, available, request]);
  if (!bundlesSupported) return <p role="note" className="text-sm text-muted">{m.spOperationalBundleUnavailable}</p>;
  if (!scaleAvailable) return <p role="status" className="text-sm text-muted">{promotionPreviewOwnerText(registry.locale.culture, currency ? "currencyPrecisionUnavailable" : "selectAValidCurrency")}</p>;
  if (!available) return <p role="status" className="text-sm text-muted">{m.spScopeLimit60}</p>;
  if (request === null || loaded.request !== request || loaded.key !== loadKey || !loaded.rows) return <p role="status" className="text-sm text-muted">{request === null || (loaded.request === request && loaded.key === loadKey && loaded.failed) ? m.scopeUnavailable : m.itemsLoading}</p>;
  const rows = loaded.rows;
  const values = scopedRewardPriceMap(reward, operational ? currency : undefined);
  const update = (next: Record<string, number>) => onChange(scopedPriceDraft(reward, rows, next, scopeKey));
  const applyGroup = () => {
    if (groupInvalid !== null || groupPrice === null || groupPrice <= 0) return;
    const next = { ...values };
    let skipped = 0;
    for (const row of rows) {
      if (scopedPriceValid(groupPrice, row.currentMinor)) next[scopedPriceKey(row)] = groupPrice;
      else skipped += 1;
    }
    if (skipped < rows.length) update(next);
    if (skipped) setFeedback(promotionPreviewText(m.spGroupSkipped, { count: fmt.format(skipped) }));
  };
  const money = (n: number) => formatMoneyInput(scopedPriceMajorToken(n, decimalPlaces), registry.locale.culture) + (currencyLabel ? " " + currencyLabel : "");
  const pageCount = Math.max(1, Math.ceil(rows.length / PAGE_SIZE));
  const currentPage = Math.min(page, pageCount - 1);
  const pageRows = rows.slice(currentPage * PAGE_SIZE, (currentPage + 1) * PAGE_SIZE);
  const rowLabel = (row: ScopedPriceRow) => row.kind === "bundle" && !operational
    ? resolveRegistryFixtureLabel(previewBundleDefinition(row.id)?.labels, registry, row.label)
    : row.label || m.scopeUnavailable;
  const sellerLabel = (row: ScopedPriceRow) => {
    if (row.kind === "bundle" && !operational) {
      const seller = PREVIEW_SELLERS.find((entry) => entry.id === row.sellerId);
      return resolveRegistryFixtureLabel(seller?.labels, registry, m.dash);
    }
    return row.seller || (!operational ? row.sellerId : null) || m.dash;
  };
  return <div className="min-w-0 space-y-3" data-testid="scoped-setprice-table" data-page={currentPage + 1} data-pages={pageCount}>
    <div className="flex flex-wrap items-end gap-2 rounded-lg border border-border p-3">
      <div className="w-full max-w-xs">
        <Field id={reward.id + "-group-price"} label={m.spGroupPrice}>
          <MoneyInput value={scopedPriceInputMajor(groupPrice, decimalPlaces)} culture={registry.locale.culture} decimalPlaces={decimalPlaces} testId="sp-group-price"
            ariaLabel={m.spGroupPrice} placeholder="0" invalidText={groupInvalid} onInvalidTextChange={setGroupInvalid}
            onChange={(_, valid, canonical) => {
              if (!valid) return;
              const minor = canonical === "" ? null : scopedPriceMinor(canonical, decimalPlaces);
              if (canonical !== "" && (minor === null || scopedPriceInputMajor(minor, decimalPlaces) === null)) { setGroupInvalid(formatMoneyInput(canonical, registry.locale.culture)); return; }
              setGroupPrice(minor);
            }} />
        </Field>
      </div>
      <Button type="button" disabled={groupInvalid !== null || groupPrice === null || groupPrice <= 0} onClick={applyGroup} data-testid="sp-group-apply">{m.spApplyGroupPrice}</Button>
      <span className="ms-auto text-xs text-muted" data-testid="sp-total-count">{promotionPreviewText(m.spTotal, { count: fmt.format(rows.length) })}</span>
    </div>
    {!operational && rows.some(row => row.kind === "bundle") ? <p className="text-xs text-muted">{m.spBundlePreviewOnly}</p> : null}
    <div className="overflow-x-auto rounded-lg border border-border">
      <table className="w-full min-w-[560px] text-start text-sm">
        <thead className="bg-secondary/30">
          <tr>
            <th className="p-2 text-start">{m.spColItem}</th>
            <th className="p-2 text-start">{m.spColVariation}</th>
            <th className="p-2 text-start">{m.spColSeller}</th>
            <th className="p-2 text-start">{m.spCurrent}</th>
            <th className="p-2 text-start">{m.spSpecial}</th>
          </tr>
        </thead>
        <tbody>{pageRows.map((row, index) => {
          const key = scopedPriceKey(row);
          const value = values[key] ?? 0;
          const globalIndex = currentPage * PAGE_SIZE + index;
          const invalidValue = value > 0 && !scopedPriceValid(value, row.currentMinor);
          const inputMajor = value > 0 ? scopedPriceInputMajor(value, decimalPlaces) : null;
          return <tr key={key} className="border-t border-border" data-testid={"sp-price-row-" + row.kind} data-row-key={key}>
            <td className="min-w-36 p-2"><div className="font-semibold break-words">{rowLabel(row)}</div>{row.kind === "bundle" ? <div className="text-xs text-muted">{m.spBundle}</div> : null}</td>
            <td className="min-w-24 p-2 text-xs text-muted break-words">{row.kind === "bundle" ? <bdi dir="ltr">v{row.version}</bdi> : (row.variant || m.dash)}</td>
            <td className="min-w-24 p-2 text-xs text-muted break-words">{sellerLabel(row)}</td>
            <td className="whitespace-nowrap p-2 tabular-nums">{money(row.currentMinor)}</td>
            <td className="min-w-32 p-2">
              <div className="max-w-40">
                {value > 0 && inputMajor === null ? <span className="text-xs text-danger">{money(value)}</span> : null}
                <MoneyInput value={inputMajor} culture={registry.locale.culture} decimalPlaces={decimalPlaces}
                  testId={"sp-row-price-" + globalIndex} ariaLabel={m.spSpecial + " " + rowLabel(row) + (row.kind === "bundle" ? " v" + row.version : "")} placeholder="0"
                  invalidText={rowInvalid[key] ?? null}
                  onInvalidTextChange={(text) => setRowInvalid((previous) => {
                    const next = { ...previous };
                    if (text === null) delete next[key]; else next[key] = text;
                    return next;
                  })}
                  onChange={(_, valid, canonical) => {
                    if (!valid) return;
                    const minor = canonical === "" ? 0 : scopedPriceMinor(canonical, decimalPlaces);
                    if (minor === null || scopedPriceInputMajor(minor, decimalPlaces) === null) {
                      setRowInvalid(previous => ({ ...previous, [key]: formatMoneyInput(canonical, registry.locale.culture) }));
                      return;
                    }
                    update({ ...values, [key]: minor });
                  }} />
              </div>
              {rowInvalid[key] ? <span className="text-xs text-danger" data-testid={"sp-row-invalid-text-" + globalIndex}>{m.moneyInvalid}</span> : null}
              {invalidValue ? <span className="text-xs text-danger" data-testid={"sp-row-invalid-" + globalIndex}>{m.spPriceExceedsCurrent}</span> : null}
            </td>
          </tr>;
        })}</tbody>
      </table>
    </div>
    {pageCount > 1 ? (
      <div className="flex flex-wrap items-center justify-between gap-2" data-testid="sp-pagination">
        <Button type="button" tone="secondary" className="min-h-9 px-3 text-xs" disabled={currentPage <= 0} onClick={() => setPage(currentPage - 1)} data-testid="sp-pager-prev">{m.spPrev}</Button>
        <span className="text-xs text-muted" data-testid="sp-pager-page">{promotionPreviewText(m.spPage, { page: fmt.format(currentPage + 1), pages: fmt.format(pageCount) })}</span>
        <Button type="button" tone="secondary" className="min-h-9 px-3 text-xs" disabled={currentPage >= pageCount - 1} onClick={() => setPage(currentPage + 1)} data-testid="sp-pager-next">{m.spNext}</Button>
      </div>
    ) : null}
    <MessageBox tone="danger" open={feedback !== null} title={m.spSpecial} text={feedback ?? ""} onClose={() => setFeedback(null)} testId="sp-group-feedback"
      actions={<Button type="button" onClick={() => setFeedback(null)}>{m.itemsViewClose}</Button>} />
  </div>;
}
