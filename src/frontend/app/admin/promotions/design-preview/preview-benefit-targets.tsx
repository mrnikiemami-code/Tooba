"use client";

/** TOOBA-S11-A — shared target selection for percentage/fixed benefits and value/basis controls. */

import { Badge, Field, Input, Select } from "../../../../design-system";
import { useRegistryLocale } from "../../../../lib/i18n/locale-context.tsx";
import { promotionPreviewMessagesFor } from "../../../../lib/i18n/promotion-preview-messages.ts";
import { PREVIEW_BRANDS, PREVIEW_CATEGORIES, PREVIEW_OFFERS, PREVIEW_SELLERS } from "./preview-fixtures-catalog.ts";
import { PreviewMultiChoice, previewChoiceOptions } from "./preview-choice.tsx";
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
    if (next === "cart") onChange({ ...reward, design: { ...reward.design, targetMode: "cart" }, target: { kind: "all" } } as PreviewReward);
    else if (next === "matched") onChange({ ...reward, design: { ...reward.design, targetMode: "matched" } } as PreviewReward);
    else onChange({ ...reward, design: { ...reward.design, targetMode: "selected" } } as PreviewReward);
  };
  const selector = "target" in reward ? reward.target : { kind: "all" as const };
  const kind = selector.kind === "condition" || selector.kind === "all" ? "offer" : selector.kind;
  const entries = kind === "offer" ? PREVIEW_OFFERS : kind === "category" ? PREVIEW_CATEGORIES : kind === "brand" ? PREVIEW_BRANDS : PREVIEW_SELLERS;
  const selectedIds = "ids" in selector && Array.isArray(selector.ids) ? selector.ids : [];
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
          <Field id={`${reward.id}-target-kind`} label={m.targetSummary}>
            <Select value={kind} onChange={(event) => {
              const next = event.target.value as "offer" | "category" | "brand" | "seller";
              onChange({ ...reward, target: { kind: next, ids: [] } } as PreviewReward);
            }}>
              <option value="offer">{m.spProduct}</option>
              <option value="category">{messages.targetCategory}</option>
              <option value="brand">{messages.targetBrand}</option>
              <option value="seller">{m.spSeller}</option>
            </Select>
          </Field>
          <PreviewMultiChoice
            testId={`promotion-preview-target-${reward.id}`}
            label={m.targetSummary}
            values={selectedIds}
            options={previewChoiceOptions(entries, locale)}
            locale={locale}
            messages={messages}
            onChange={(ids) => onChange({ ...reward, target: { kind, ids } } as PreviewReward)}
          />
          {selectedIds.length > 0 ? <p className="text-[11px] text-muted">{m.targetSummary}: {selectedIds.map((id) => offerLabel(id, registry.locale.culture)).join(" · ")}</p> : <p className="text-[11px] text-warning">{m.targetIncomplete}</p>}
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
