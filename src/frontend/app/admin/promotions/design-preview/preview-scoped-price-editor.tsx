"use client";
import { useEffect, useState } from "react";
import { Button, Field, Input, MessageBox } from "../../../../design-system";
import { useRegistryLocale } from "../../../../lib/i18n/locale-context.tsx";
import { promotionPreviewMessagesFor, promotionPreviewText } from "../../../../lib/i18n/promotion-preview-messages.ts";
import { resolveRegistryFixtureLabel } from "../../../../lib/i18n/registry-locale-model.ts";
import type { PreviewReward } from "./preview-model-rewards.ts";
import type { PreviewItemScope } from "./preview-model-item-scope.ts";
import type { ItemScopeResolutionState } from "./preview-item-scope-resolution.ts";
import { previewBundleDefinition } from "./preview-model-set-price.ts";
import { scopedPriceAvailable, scopedPriceDraft, scopedPriceKey, scopedPriceValid, scopedRewardPriceMap, type ScopedPriceRow } from "./preview-scoped-price-model.ts";
import { readScopedPriceRows, scopedPriceScopeKey } from "./preview-scoped-price-data.ts";

function priceNumber(raw: string): number | undefined {
  const value = raw.replace(/[۰-۹]/g, d => String("۰۱۲۳۴۵۶۷۸۹".indexOf(d))).replace(/[٠-٩]/g, d => String("٠١٢٣٤٥٦٧٨٩".indexOf(d)));
  if (!/^\d*$/.test(value)) return undefined;
  const n = Number(value);
  return Number.isSafeInteger(n) ? n : undefined;
}
type Loaded = { key: string; rows: ScopedPriceRow[] | null; failed: boolean };
export function PreviewScopedPriceEditor({ reward, scope, scopeState, currency, currencyLabel, sellerId, onChange }: {
  reward: PreviewReward; scope?: PreviewItemScope; scopeState?: ItemScopeResolutionState; currency: string; currencyLabel: string;
  sellerId?: string | null; onChange: (reward: PreviewReward) => void;
}) {
  const registry = useRegistryLocale();
  const m = promotionPreviewMessagesFor(registry.locale.culture);
  const fmt = new Intl.NumberFormat(registry.locale.culture);
  const scopeKey = scopedPriceScopeKey(scope, currency, sellerId);
  const available = scopedPriceAvailable(scope, scopeState);
  const fingerprint = scopeState?.status === "ready" ? scopeState.result.fingerprint : "";
  const loadKey = JSON.stringify([scopeKey, fingerprint, registry.locale.culture]);
  const [loaded, setLoaded] = useState<Loaded>({ key: "", rows: null, failed: false });
  const [groupPrice, setGroupPrice] = useState(0);
  const [feedback, setFeedback] = useState<string | null>(null);
  useEffect(() => {
    if (!available) return;
    const controller = new AbortController();
    let alive = true;
    void readScopedPriceRows(scope, currency, registry.locale.culture, sellerId, { state: scopeState, signal: controller.signal }).then(rows => {
      if (alive) setLoaded({ key: loadKey, rows, failed: false });
    }).catch(() => {
      if (alive) setLoaded({ key: loadKey, rows: null, failed: true });
    });
    return () => { alive = false; controller.abort(); };
    // Only commercial scope identity and culture control the read; price keystrokes must not reload rows.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [loadKey, available]);
  if (!available) return <p role="status" className="text-sm text-muted">{m.spScopeLimit60}</p>;
  if (loaded.key !== loadKey || !loaded.rows) return <p role="status" className="text-sm text-muted">{loaded.key === loadKey && loaded.failed ? m.scopeUnavailable : m.itemsLoading}</p>;
  const rows = loaded.rows;
  const values = scopedRewardPriceMap(reward);
  const update = (next: Record<string, number>) => onChange(scopedPriceDraft(reward, rows, next, scopeKey));
  const applyGroup = () => {
    const next = { ...values };
    let skipped = 0;
    for (const row of rows) {
      if (scopedPriceValid(groupPrice, row.currentMinor)) next[scopedPriceKey(row)] = groupPrice;
      else skipped += 1;
    }
    if (skipped < rows.length) update(next);
    if (skipped) setFeedback(promotionPreviewText(m.spGroupSkipped, { count: fmt.format(skipped) }));
  };
  const money = (n: number) => fmt.format(n) + (currencyLabel ? " " + currencyLabel : "");
  const priceInput = (value: number, change: (n: number) => void, testId: string) => <Input type="text" inputMode="numeric" className="!text-start" value={value > 0 ? String(value) : ""} placeholder="0" data-testid={testId}
    onChange={event => { const parsed = priceNumber(event.target.value); if (parsed !== undefined) change(parsed); }} />;
  return <div className="min-w-0 space-y-3" data-testid="scoped-setprice-table">
    <div className="flex flex-wrap items-end gap-2 rounded-lg border border-border p-3">
      <div className="w-full max-w-xs">
        <Field id={reward.id + "-group-price"} label={m.spGroupPrice}>{priceInput(groupPrice, setGroupPrice, "sp-group-price")}</Field>
      </div>
      <Button type="button" disabled={groupPrice <= 0} onClick={applyGroup} data-testid="sp-group-apply">{m.spApplyGroupPrice}</Button>
    </div>
    {rows.some(row => row.kind === "bundle") ? <p className="text-xs text-muted">{m.spBundlePreviewOnly}</p> : null}
    <div className="overflow-x-auto rounded-lg border border-border">
      <table className="w-full text-start text-sm">
        <thead className="bg-secondary/30"><tr><th className="p-3 text-start">{m.itemsColProduct}</th><th className="p-3 text-start">{m.spCurrent}</th><th className="p-3 text-start">{m.spSpecial}</th></tr></thead>
        <tbody>{rows.map((row, i) => {
          const key = scopedPriceKey(row);
          const value = values[key] ?? 0;
          const label = row.kind === "bundle" ? resolveRegistryFixtureLabel(previewBundleDefinition(row.id)?.labels, registry, row.label) : row.label;
          return <tr key={key} className="border-t border-border" data-testid={"sp-price-row-" + row.kind}>
            <td className="min-w-40 p-3"><div className="font-semibold">{label}</div><div className="text-xs text-muted">{row.kind === "bundle" ? m.spBundle : row.detail}</div></td>
            <td className="whitespace-nowrap p-3 tabular-nums">{money(row.currentMinor)}</td>
            <td className="min-w-32 p-3"><div className="max-w-xs">{priceInput(value, n => update({ ...values, [key]: n }), "sp-row-price-" + i)}</div>{value > 0 && !scopedPriceValid(value, row.currentMinor) ? <span className="text-xs text-danger">{m.spPriceExceedsCurrent}</span> : null}</td>
          </tr>;
        })}</tbody>
      </table>
    </div>
    <MessageBox open={feedback !== null} title={m.spSpecial} text={feedback ?? ""} onClose={() => setFeedback(null)} testId="sp-group-feedback"
      actions={<Button type="button" onClick={() => setFeedback(null)}>{m.itemsViewClose}</Button>} />
  </div>;
}
