"use client";

/** TOOBA-S11-A — shared target selection for percentage/fixed benefits and value/basis controls. */

import { Badge, Field, Input, Select } from "../../../../design-system";
import { useRegistryLocale } from "../../../../lib/i18n/locale-context.tsx";
import { promotionPreviewMessagesFor } from "../../../../lib/i18n/promotion-preview-messages.ts";
import { PREVIEW_BRANDS, PREVIEW_CATEGORIES, PREVIEW_OFFERS, PREVIEW_SELLERS } from "./preview-fixtures-catalog.ts";
import { OwnerReferencePicker } from "./preview-owner-reference-picker.tsx";
import type { OwnerRef } from "./preview-owner-conditions.ts";
import type { PreviewEdition, PreviewRewardTargetMode } from "./preview-model-final-preview.ts";
import { previewFixedBasis, previewRewardTargetMode } from "./preview-model-final-preview.ts";
import type { PreviewReward } from "./preview-model-rewards.ts";
import type { PreviewLocale } from "./preview-model.ts";
import type { PreviewMessages } from "./preview-i18n.ts";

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
  const kind = selector.kind === "condition" || selector.kind === "all" ? "offer" : selector.kind;
  const selectedIds = "ids" in selector && Array.isArray(selector.ids) ? selector.ids : [];
  const selected: OwnerRef[] = selectedIds.map(id => ({id, label:offerLabel(id,registry.locale.culture),source:"reference"}));
  const updateSelection = (rows:OwnerRef[], snapshot:import("../../../../design-system").AppGridSelectionSnapshot|null) =>
    onChange({ ...reward, target:{kind,ids:rows.map(row=>row.id)}, design:{...reward.design,targetSelectionPreview:snapshot??undefined} } as PreviewReward);
  return (
    <div className="space-y-1.5" data-testid="promotion-preview-benefit-target">
      <Field id={`${reward.id}-target`} label={m.targetTitle}>
        <Select value={mode} data-testid={`${reward.id}-target-select`} onChange={(event) => setMode(event.target.value as PreviewRewardTargetMode)}>
          <option value="matched" disabled={!matchedAvailable}>{m.targetMatched}</option>
          <option value="cart">{cartLabel}</option>
          <option value="selected">{m.targetSelected}</option>
        </Select>
      </Field>
      {mode === "matched" && !matchedAvailable ? <p className="text-[11px] text-warning">{m.targetMatchedDisabled}</p> : null}
      {mode === "selected" ? (
        <>
          <Field id={`${reward.id}-target-kind`} label={m.targetReferenceType}>
            <Select value={kind} onChange={(event) => {
              const next = event.target.value as "offer" | "category" | "brand" | "seller";
              onChange({ ...reward, target: { kind: next, ids: [] }, design:{...reward.design,targetSelectionPreview:undefined} } as PreviewReward);
            }}>
              <option value="offer">{m.spProduct}</option>
              <option value="category">{messages.targetCategory}</option>
              <option value="brand">{messages.targetBrand}</option>
              <option value="seller">{m.spSeller}</option>
            </Select>
          </Field>
          <OwnerReferencePicker key={kind} kind={kind} label={m.targetManage} value={selected} locale={locale}
            onChange={rows=>updateSelection(rows,null)} previewBulk={{snapshot:reward.design?.targetSelectionPreview??null,onChange:updateSelection}}/>
        </>
      ) : null}
    </div>
  );
}

export function PreviewFixedValueFields({ reward, currencyLabel, onChange }: { reward: PreviewReward; currencyLabel: string; onChange: (reward: PreviewReward) => void }) {
  const registry = useRegistryLocale();
  const m = promotionPreviewMessagesFor(registry.locale.culture);
  const basis = previewFixedBasis(reward);
  const amount = reward.kind === "line-fixed" || reward.kind === "cart-fixed" ? reward.amountMinor : 0;
  return (
    <div className="grid gap-2 sm:grid-cols-2" data-testid="promotion-preview-fixed-basis">
      <Field id={`${reward.id}-basis`} label={m.basisLabel}>
        <Select value={basis} data-testid={`${reward.id}-basis-select`} onChange={(event) => onChange({ ...reward, design: { ...reward.design, amountBasis: event.target.value as "per-unit" | "total" } } as PreviewReward)}>
          <option value="per-unit">{m.basisPerUnit}</option>
          <option value="total">{m.basisTotal}</option>
        </Select>
      </Field>
      <Field id={`${reward.id}-amount`} label={m.amountValue} hint={currencyLabel}>
        <Input type="number" inputMode="numeric" min={0} step={1000} dir="ltr" data-testid={`${reward.id}-amount-input`} value={String(amount)}
          onChange={(event) => onChange({ ...reward, amountMinor: Math.max(0, Number(event.target.value) || 0) } as PreviewReward)} />
      </Field>
      <span className="text-[11px] text-muted">{m.basisNoLine}</span>
      <Badge tone="info">{currencyLabel}</Badge>
    </div>
  );
}

export function offerLabel(offerId: string, culture: string): string {
  const entry = [...PREVIEW_OFFERS, ...PREVIEW_CATEGORIES, ...PREVIEW_BRANDS, ...PREVIEW_SELLERS].find((row) => row.id === offerId);
  if (!entry) return offerId;
  return entry.labels[culture.toLowerCase().startsWith("fa") ? "lang-fa" : "lang-en"] ?? offerId;
}
