"use client";

/** TOOBA-S11-A — shared target selection for percentage/fixed benefits and value/basis controls. */

import { Button, Field, Input } from "../../../../design-system";
import type { AppGridSelectionSnapshot } from "../../../../design-system";
import { useRegistryLocale } from "../../../../lib/i18n/locale-context.tsx";
import { resolveRegistryFixtureLabel, type RegistryLocaleState } from "../../../../lib/i18n/registry-locale-model.ts";
import { promotionPreviewMessagesFor } from "../../../../lib/i18n/promotion-preview-messages.ts";
import { PREVIEW_BRANDS, PREVIEW_CATEGORIES, PREVIEW_OFFERS, PREVIEW_SELLERS } from "./preview-fixtures-catalog.ts";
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
  const selected: OwnerRef[] = selectedIds.map(id => ({id, label:offerLabel(id,registry),source:"reference"}));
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

export function PreviewFixedAmountField({ reward, currencyLabel, onChange }: { reward: PreviewReward; currencyLabel: string; onChange: (reward: PreviewReward) => void }) {
  const registry = useRegistryLocale();
  const m = promotionPreviewMessagesFor(registry.locale.culture);
  if (reward.kind !== "line-fixed" && reward.kind !== "cart-fixed") return null;
  return (
    <div className="max-w-xs">
      <Field id={`${reward.id}-amount`} label={m.fixedDiscountAmount}>
        <div className="relative min-w-0">
          <Input type="text" inputMode="numeric" dir={registry.locale.direction} className="!text-start pe-20"
            data-testid={`${reward.id}-amount-input`} value={reward.amountMinor === 0 ? "" : String(reward.amountMinor)} placeholder="0"
            onChange={event => { const value = fixedInteger(event.target.value); if (value !== undefined) onChange({ ...reward, amountMinor: value ?? 0 }); }} />
          {currencyLabel ? <span aria-hidden className="pointer-events-none absolute inset-y-0 end-3 flex items-center text-xs text-muted">{currencyLabel}</span> : null}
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

export function PreviewFixedValueFields({ reward, onChange }: { reward: PreviewReward; onChange: (reward: PreviewReward) => void }) {
  const registry = useRegistryLocale();
  const m = promotionPreviewMessagesFor(registry.locale.culture);
  if (reward.kind !== "line-fixed" && reward.kind !== "cart-fixed") return null;
  const basis = previewFixedBasis(reward);
  const repeating = basis === "total" && reward.design?.repeatEnabled === true;
  return (
    <div className="space-y-3" data-testid="promotion-preview-fixed-basis">
      <FixedRadioGroup<"total" | "per-unit"> name={`${reward.id}-basis`} label={m.basisLabel} testId="fixed-basis-radios"
        options={[{ value: "total", label: m.basisTotal }, { value: "per-unit", label: m.basisPerUnit }]} value={basis}
        onChange={amountBasis => onChange({ ...reward, design: { ...reward.design, amountBasis, repeatEnabled: amountBasis === "total" && reward.design?.repeatEnabled === true, repeatStep: amountBasis === "total" ? reward.design?.repeatStep : null, repeatCap: amountBasis === "total" ? reward.design?.repeatCap : null } })} />
      {basis === "total" ? (
        <>
          <FixedRadioGroup<"once" | "repeat"> name={`${reward.id}-repeat`} label={m.repeatLabel} testId="fixed-repeat-radios"
            options={[{ value: "once", label: m.repeatOnce }, { value: "repeat", label: m.repeatTimes }]} value={repeating ? "repeat" : "once"}
            onChange={mode => onChange({ ...reward, design: { ...reward.design, repeatEnabled: mode === "repeat", repeatStep: mode === "repeat" ? reward.design?.repeatStep : null, repeatCap: mode === "repeat" ? reward.design?.repeatCap : null } })} />
          {repeating ? (
            <div className="max-w-xs">
              <Field id={`${reward.id}-repeat-step`} label={m.fixedRepeatQuantity}>
                <Input type="text" inputMode="numeric" dir={registry.locale.direction} className="!text-start" data-testid="fixed-repeat-step"
                  value={reward.design?.repeatStep == null ? "" : String(reward.design.repeatStep)}
                  onChange={event => { const value = fixedInteger(event.target.value); if (value !== undefined) onChange({ ...reward, design: { ...reward.design, repeatStep: value } }); }} />
              </Field>
            </div>
          ) : null}
        </>
      ) : null}
    </div>
  );
}

function offerLabel(offerId: string, registry: RegistryLocaleState): string {
  const entry = [...PREVIEW_OFFERS, ...PREVIEW_CATEGORIES, ...PREVIEW_BRANDS, ...PREVIEW_SELLERS].find((row) => row.id === offerId);
  if (!entry) return offerId;
  return resolveRegistryFixtureLabel(entry.labels,registry,offerId);
}
