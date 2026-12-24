"use client";

/** TOOBA-S11-A — shared target selection for percentage/fixed benefits and value/basis controls. */

import { useApprovedCatalog } from "./catalog-context.tsx";
import type { ApprovedCatalogSnapshot } from "./catalog-snapshot.ts";
import { useEffect, useState } from "react";
import { Button, Field, Input, MoneyInput } from "../../../design-system";
import type { AppGridSelectionSnapshot } from "../../../design-system";
import { useRegistryLocale } from "../../../lib/i18n/locale-context.tsx";
import { resolveRegistryFixtureLabel, type RegistryLocaleState } from "../../../lib/i18n/registry-locale-model.ts";
import { promotionPreviewMessagesFor, promotionPreviewText } from "../../../lib/i18n/promotion-preview-messages.ts";
import type { PreviewFixedCombinationAvailability, PreviewFixedMode } from "./preview-fixed-combination.ts";
import {
  PREVIEW_FIXED_COMBINATION_PAGE_SIZE,
  PREVIEW_FIXED_COMBINATION_MAX_PRODUCTS,
  previewCombinationQuantityValid,
  previewFixedLegacyAggregate,
  previewFixedMode,
  previewSyncCombinationRows,
} from "./preview-fixed-combination.ts";
import { OwnerReferencePicker } from "./preview-owner-reference-picker.tsx";
import type { OwnerRef } from "./preview-owner-conditions.ts";
import type { PreviewEdition, PreviewRewardTargetMode } from "./preview-model-final-preview.ts";
import { previewFixedBasis, previewRewardTargetMode } from "./preview-model-final-preview.ts";
import type { PreviewReward } from "./preview-model-rewards.ts";
import type { PreviewLocale } from "./preview-model.ts";
import type { PreviewMessages } from "./preview-i18n.ts";

type RefKind = "offer" | "category" | "brand" | "seller";

export function PreviewBenefitTarget({
  reward, edition, matchedAvailable, locale, messages, onChange,
}: {
  reward: PreviewReward;
  edition: PreviewEdition;
  matchedAvailable: boolean;
  locale: PreviewLocale;
  messages: PreviewMessages;
  onChange: (reward: PreviewReward) => void;
}) {
  const catalog = useApprovedCatalog();
  const registry = useRegistryLocale();
  const m = promotionPreviewMessagesFor(registry.locale.culture);
  const culture = registry.locale.culture;
  const mode = previewRewardTargetMode(reward);
  const cartLabel = edition === "marketplace-seller" ? m.targetCartSeller : edition === "single-store" ? m.targetCartStore : m.targetCartPlatform;
  const setMode = (next: PreviewRewardTargetMode) => {
    if (next === mode) return;
    const nextReward = reward.kind === "cart-percentage" && next !== "cart" ? { ...reward, kind: "line-percentage" as const } :
      reward.kind === "cart-fixed" && next !== "cart" ? { ...reward, kind: "line-fixed" as const } : reward;
    onChange({ ...nextReward, design: { ...reward.design, targetMode: next, targetSelectionPreview: undefined },
      target: next === "cart" ? { kind: "all" } : { kind: "offer", ids: [] } } as PreviewReward);
  };
  const selector = "target" in reward ? reward.target : { kind: "all" as const };
  const kind: RefKind = selector.kind === "condition" || selector.kind === "all" ? "offer" : selector.kind;
  const selectedIds = "ids" in selector && Array.isArray(selector.ids) ? selector.ids : [];
  const snapshot = reward.design?.targetSelectionPreview ?? null;
  const selectedCount = snapshot?.selectedCount ?? selectedIds.length;
  const selected: OwnerRef[] = selectedIds.map(id => ({id, label:offerLabel(id,registry,catalog),source:"reference"}));
  const updateSelection = (rows:OwnerRef[], nextSnapshot:AppGridSelectionSnapshot|null) =>
    onChange({ ...reward, target:{kind,ids:rows.map(row=>row.id)}, design:{...reward.design,targetSelectionPreview:nextSnapshot??undefined} } as PreviewReward);
  const clearSelection = () => onChange({ ...reward, target: { kind, ids: [] }, design: { ...reward.design, targetSelectionPreview: undefined } } as PreviewReward);
  const refKinds: readonly { kind: RefKind; label: string }[] = [
    { kind: "offer", label: m.spProduct },
    { kind: "category", label: messages.targetCategory },
    { kind: "brand", label: messages.targetBrand },
    { kind: "seller", label: m.spSeller },
  ];
  const radios: readonly { value: PreviewRewardTargetMode; label: string }[] = [
    { value: "cart", label: cartLabel },
    ...(matchedAvailable ? [{ value: "matched" as const, label: m.targetMatched }] : []),
    { value: "selected", label: m.targetSelected },
  ];
  return (
    <div className="space-y-2" data-testid="promotion-preview-benefit-target">
      <fieldset className="min-w-0" data-testid="benefit-target-radios">
        <legend className="mb-1 text-[11px] font-bold text-muted">{m.targetTitle}</legend>
        <div className={`grid gap-1.5 ${matchedAvailable ? "sm:grid-cols-3" : "sm:grid-cols-2"}`}>
          {radios.map((option) => (
            <label key={option.value} data-testid={`target-radio-${option.value}`}
              className={`flex min-h-10 min-w-0 cursor-pointer items-center gap-2 rounded-lg border p-2 text-xs ${mode === option.value ? "border-primary bg-primary/5 font-bold" : "border-border bg-surface"}`}>
              <input type="radio" name={`${reward.id}-target`} value={option.value} checked={mode === option.value}
                onChange={() => setMode(option.value)} />
              <span className="min-w-0 break-words">{option.label}</span>
            </label>
          ))}
        </div>
      </fieldset>
      {mode === "selected" ? (
        <div className="space-y-2 rounded-lg border border-border p-2" data-testid="benefit-target-selected">
          <div className="flex flex-wrap items-center gap-1" role="group" aria-label={m.targetReferenceType} data-testid="benefit-reference-types">
            {refKinds.map((option) => (
              <Button key={option.kind} type="button" tone={kind === option.kind ? "primary" : "secondary"}
                className="min-h-8 px-2 text-[11px]" aria-pressed={kind === option.kind} data-testid={`reference-type-${option.kind}`}
                onClick={() => { if (option.kind !== kind) onChange({ ...reward, target: { kind: option.kind, ids: [] }, design: { ...reward.design, targetSelectionPreview: undefined } } as PreviewReward); }}>
                {option.label}
              </Button>
            ))}
          </div>
          <div className="flex flex-wrap items-center gap-2">
            <span className="text-xs font-bold text-foreground" data-testid="benefit-target-count">{m.targetSelected}: {new Intl.NumberFormat(culture).format(selectedCount)}</span>
            <OwnerReferencePicker key={kind} kind={kind} label={m.targetManage} value={selected} locale={locale}
              triggerLabel={m.targetManage} triggerTone="primary"
              onChange={rows=>updateSelection(rows,null)} previewBulk={{snapshot,onChange:updateSelection}}/>
            <Button type="button" tone="ghost" className="px-2 text-xs text-danger" disabled={selectedCount === 0}
              onClick={clearSelection} data-testid="benefit-target-clear">{m.targetClear}</Button>
          </div>
        </div>
      ) : null}
    </div>
  );
}

/** Same compact monetary input and logical alignment as the accepted percentage editor. */
function fixedInteger(raw: string): number | null | undefined {
  const normalized = raw.replace(/[۰-۹]/g, digit => String("۰۱۲۳۴۵۶۷۸۹".indexOf(digit)))
    .replace(/[٠-٩]/g, digit => String("٠١٢٣٤٥٦٧٨٩".indexOf(digit)));
  if (!/^\d*$/.test(normalized)) return undefined;
  if (!normalized) return null;
  const parsed = Number(normalized);
  return Number.isSafeInteger(parsed) ? parsed : undefined;
}

export function PreviewFixedAmountField({ reward, currencyLabel, currencyDecimals, onChange, onInvalidChange }: { reward: PreviewReward; currencyLabel: string; currencyDecimals: number; onChange: (reward: PreviewReward) => void; onInvalidChange?: (invalid: boolean) => void }) {
  const registry = useRegistryLocale();
  const [invalid, setInvalid] = useState(false);
  useEffect(() => { onInvalidChange?.(invalid); }, [invalid, onInvalidChange]);
  const m = promotionPreviewMessagesFor(registry.locale.culture);
  if (reward.kind !== "line-fixed" && reward.kind !== "cart-fixed") return null;
  return (
    <div className="max-w-xs">
      <Field id={`${reward.id}-amount`} label={m.fixedDiscountAmount}>
        <div className="relative min-w-0">
          <MoneyInput value={reward.amountMinor} culture={registry.locale.culture} decimalPlaces={currencyDecimals}
            testId={`${reward.id}-amount-input`} suffix={currencyLabel || undefined}
            onInvalidTextChange={(text) => setInvalid(text !== null)}
            onChange={(value, valid) => { if (!valid) return; onChange({ ...reward, amountMinor: value ?? 0 }); }} />
        </div>
      </Field>
    </div>
  );
}

function FixedRadioGroup<T extends string>({ name, label, options, value, onChange, testId }: {
  name: string; label: string; options: readonly { value: T; label: string }[]; value: T; onChange: (value: T) => void; testId: string;
}) {
  return (
    <fieldset className="min-w-0" data-testid={testId}>
      <legend className="mb-1 text-[11px] font-bold text-muted">{label}</legend>
      <div className="grid gap-1.5 sm:grid-cols-2">
        {options.map(option => (
          <label key={option.value} className={`flex min-h-10 min-w-0 cursor-pointer items-center gap-2 rounded-lg border p-2 text-xs ${value === option.value ? "border-primary bg-primary/5 font-bold" : "border-border bg-surface"}`}>
            <input type="radio" name={name} value={option.value} checked={value === option.value} onChange={() => onChange(option.value)} />
            <span className="min-w-0 break-words">{option.label}</span>
          </label>
        ))}
      </div>
    </fieldset>
  );
}

export function PreviewFixedValueFields({ reward, onChange, combination }: { reward: PreviewReward; onChange: (reward: PreviewReward) => void; combination?: PreviewFixedCombinationAvailability }) {
  const registry = useRegistryLocale();
  const m = promotionPreviewMessagesFor(registry.locale.culture);
  const fmt = new Intl.NumberFormat(registry.locale.culture);
  const [page, setPage] = useState(0);
  if (reward.kind !== "line-fixed" && reward.kind !== "cart-fixed") return null;
  const design = reward.design;
  const legacy = previewFixedLegacyAggregate(design);
  const mode = previewFixedMode(design?.fixedMode, design?.amountBasis);
  const available = combination?.status === "available" ? combination : null;
  const unavailable = combination?.status === "hidden" ? combination : null;
  const unavailableText = unavailable?.reason === "too-many" && unavailable.productCount !== undefined
    ? promotionPreviewText(m.fixedCombinationTooMany, { limit: fmt.format(PREVIEW_FIXED_COMBINATION_MAX_PRODUCTS), count: fmt.format(unavailable.productCount) })
    : unavailable?.reason === "ambiguous" ? m.fixedCombinationAmbiguous
    : unavailable?.reason === "scope" || unavailable?.reason === "zero" ? m.fixedCombinationSelectItems
    : unavailable?.pending ? m.quantityScopePending
    : m.fixedCombinationNoProducts;
  const unavailableIsError = mode === "combination";
  const switchMode = (next: PreviewFixedMode) => {
    const quantities = next === "combination" && available
      ? previewSyncCombinationRows(design?.combinationQuantities, available.products)
      : undefined;
    onChange({
      ...reward,
      design: {
        ...design,
        fixedMode: next,
        amountBasis: next === "per-unit" ? "per-unit" : "total",
        repeatEnabled: false,
        repeatStep: null,
        combinationQuantities: quantities,
        combinationScopeFingerprint: next === "combination" && available ? available.fingerprint : undefined,
      },
    });
    setPage(0);
  };
  if (legacy) {
    return (
      <div className="space-y-2 rounded-lg border border-warning/40 bg-warning/5 p-2" data-testid="promotion-preview-fixed-basis">
        <div className="space-y-2" data-testid="fixed-legacy-repair">
          <p role="status" className="text-xs text-warning">{m.fixedLegacyRepair}</p>
          <div className="flex flex-wrap gap-2">
            {available ? (
              <Button type="button" tone="primary" className="min-h-9 px-2 text-xs" data-testid="fixed-legacy-repair-combination" onClick={() => switchMode("combination")}>{m.fixedLegacyRepairCombination}</Button>
            ) : null}
            <Button type="button" tone="secondary" className="min-h-9 px-2 text-xs" data-testid="fixed-legacy-repair-once" onClick={() => switchMode("once")}>{m.fixedLegacyRepairOnce}</Button>
            <Button type="button" tone="secondary" className="min-h-9 px-2 text-xs" data-testid="fixed-legacy-repair-per-unit" onClick={() => switchMode("per-unit")}>{m.fixedLegacyRepairPerUnit}</Button>
          </div>
        </div>
      </div>
    );
  }
  const modeOptions: readonly { value: PreviewFixedMode; label: string }[] = [
    { value: "once", label: m.fixedModeOnce },
    { value: "per-unit", label: m.fixedModePerUnit },
    ...(available ? [{ value: "combination" as const, label: m.fixedModeCombination }] : []),
  ];
  const rows = mode === "combination" && available ? previewSyncCombinationRows(design?.combinationQuantities, available.products) : [];
  const pages = Math.max(1, Math.ceil(rows.length / PREVIEW_FIXED_COMBINATION_PAGE_SIZE));
  const currentPage = Math.min(page, pages - 1);
  const pageRows = rows.slice(currentPage * PREVIEW_FIXED_COMBINATION_PAGE_SIZE, (currentPage + 1) * PREVIEW_FIXED_COMBINATION_PAGE_SIZE);
  const setQuantity = (productId: string, quantity: number | null) => {
    if (!available) return;
    const nextRows = rows.map((row) => row.productId === productId ? { ...row, quantity } : row);
    onChange({
      ...reward,
      design: { ...design, fixedMode: "combination", amountBasis: "total", repeatEnabled: false, repeatStep: null, combinationQuantities: nextRows, combinationScopeFingerprint: available.fingerprint },
    });
  };
  return (
    <div className="space-y-3" data-testid="promotion-preview-fixed-basis">
      <FixedRadioGroup<PreviewFixedMode> name={`${reward.id}-mode`} label={m.fixedModeLabel} testId="fixed-mode-radios"
        options={modeOptions} value={mode} onChange={switchMode} />
      {unavailable && mode === "combination" ? (
        <p role={unavailableIsError && !unavailable.pending ? "alert" : "status"} className={`rounded-lg border px-3 py-2 text-sm ${unavailableIsError && !unavailable.pending ? "border-danger/40 bg-danger/5 text-danger font-medium" : "border-border bg-secondary/30 text-muted"}`} data-testid={mode === "combination" ? "fixed-combination-blocked" : "fixed-combination-unavailable"}>
          {unavailableText}
        </p>
      ) : null}
      {mode === "combination" && available ? (
        <div className="space-y-2" data-testid="fixed-combination-editor">
          <p className="text-xs font-medium text-muted" data-testid="fixed-combination-total">{promotionPreviewText(m.fixedCombinationProductCount, { count: fmt.format(available.products.length) })}</p>
          <div className="space-y-1.5" data-testid="fixed-combination-rows">
            {pageRows.map((row) => (
              <div key={row.productId} data-testid={`fixed-combo-row-${row.productId}`} className="flex min-w-0 items-center justify-between gap-2 rounded-lg border border-border p-2">
                <span className="min-w-0 break-words text-sm">{row.productName}</span>
                <label className="flex shrink-0 items-center gap-1">
                  <span className="sr-only">{m.fixedCombinationQuantityLabel}</span>
                  <Input type="text" inputMode="numeric" dir="ltr" className="!w-24 !min-h-9 !text-center"
                    aria-label={`${m.fixedCombinationQuantityLabel} ${row.productName}`} data-testid={`fixed-combo-qty-${row.productId}`}
                    value={row.quantity == null ? "" : String(row.quantity)} placeholder="—"
                    onChange={(event) => {
                      const value = fixedInteger(event.target.value);
                      if (value === undefined) return;
                      if (value !== null && !previewCombinationQuantityValid(value)) return;
                      setQuantity(row.productId, value);
                    }} />
                </label>
              </div>
            ))}
          </div>
          {pages > 1 ? (
            <div className="flex items-center justify-between gap-2" data-testid="fixed-combination-pagination">
              <Button type="button" tone="secondary" className="min-h-9 px-2 text-xs" disabled={currentPage <= 0} onClick={() => setPage(currentPage - 1)} data-testid="fixed-combo-prev">{m.fixedCombinationPrev}</Button>
              <span className="text-xs text-muted" data-testid="fixed-combo-page">{promotionPreviewText(m.fixedCombinationPage, { page: fmt.format(currentPage + 1), pages: fmt.format(pages) })}</span>
              <Button type="button" tone="secondary" className="min-h-9 px-2 text-xs" disabled={currentPage >= pages - 1} onClick={() => setPage(currentPage + 1)} data-testid="fixed-combo-next">{m.fixedCombinationNext}</Button>
            </div>
          ) : null}
        </div>
      ) : null}
    </div>
  );
}

function offerLabel(offerId: string, registry: RegistryLocaleState, catalog: ApprovedCatalogSnapshot): string {
  const { PREVIEW_OFFERS, PREVIEW_CATEGORIES, PREVIEW_BRANDS, PREVIEW_SELLERS } = catalog;
  const entry = [...PREVIEW_OFFERS, ...PREVIEW_CATEGORIES, ...PREVIEW_BRANDS, ...PREVIEW_SELLERS].find((row) => row.id === offerId);
  if (!entry) return offerId;
  return resolveRegistryFixtureLabel(entry.labels,registry,offerId);
}
