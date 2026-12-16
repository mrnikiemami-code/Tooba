"use client";

/** BENEFITS-V2 — one benefit editor at a time, using the existing economic field components. */

import { useState } from "react";
import { Field, Input, Select } from "../../../../design-system";
import { useRegistryLocale } from "../../../../lib/i18n/locale-context.tsx";
import { resolveRegistryFixtureLabel } from "../../../../lib/i18n/registry-locale-model.ts";
import { promotionPreviewMessagesFor } from "../../../../lib/i18n/promotion-preview-messages.ts";
import { PREVIEW_SHARED_BUNDLE, previewRewardRepeatable } from "./preview-model-final-preview.ts";
import type { PreviewEdition } from "./preview-model-final-preview.ts";
import type { PreviewReward } from "./preview-model-rewards.ts";
import type { PreviewLocale } from "./preview-model.ts";
import type { PreviewMessages } from "./preview-i18n.ts";
import type { PreviewBenefitUiType } from "./preview-model-benefits-v2.ts";
import { PreviewFixedAmountField, PreviewFixedValueFields } from "./preview-benefit-targets.tsx";
import {
  PreviewCashbackFields, PreviewGiftFields, PreviewLoyaltyFields, PreviewRepeatControl, PreviewShippingFields,
} from "./preview-benefit-fields.tsx";
import { PreviewSetPriceFields } from "./preview-set-price-fields.tsx";
import { previewFixedCombinationAvailability } from "./preview-fixed-combination.ts";
import { PreviewTierBenefitEditor } from "./preview-tier-benefit-editor.tsx";

const PERSIAN_DIGITS = "۰۱۲۳۴۵۶۷۸۹";
const parsePercent = (raw: string): number => {
  const normalized = raw.replace(/[۰-۹]/g, (d) => String(PERSIAN_DIGITS.indexOf(d))).replace(/[٫,]/g, ".").replace(/[^\d.]/g, "");
  const oneDot = normalized.split(".").slice(0, 2).join(".");
  return oneDot === "" || oneDot === "." ? 0 : Number(oneDot);
};
const percentText = (bps: number): string => bps <= 0 ? "" : String(bps / 100);
const clampPercentBps = (raw: string): number => Math.round(Math.max(0, Math.min(100, parsePercent(raw))) * 100);

/** Raw text is kept while typing so decimals such as 12.5 are authorable; value normalizes on blur. */
function PercentField({ id, label, bps, onChange }: { id: string; label: string; bps: number; onChange: (bps: number) => void }) {
  const registry = useRegistryLocale();
  const [text, setText] = useState<string | null>(null);
  return (
    <Field id={id} label={label}>
      <div className="relative min-w-0">
        <Input type="text" inputMode="decimal" dir={registry.locale.direction} className="!text-start pe-8" data-testid="benefit-percent-input"
          value={text ?? percentText(bps)} placeholder="0"
          onFocus={() => setText(percentText(bps))}
          onBlur={() => setText(null)}
          onChange={(event) => { setText(event.target.value); onChange(clampPercentBps(event.target.value)); }} />
        <span aria-hidden className="pointer-events-none absolute inset-y-0 end-3 flex items-center text-xs text-muted">%</span>
      </div>
    </Field>
  );
}

export function PreviewBenefitTypeEditor({
  type, reward, currency, currencyLabel, currencyDecimals = 0, edition, matchedAvailable, locale, messages, onChange, sellerId, scopeManaged = false, scopeStatusText = "", legacyReadonly = false, itemScope, sellerPreviewId, scopeState, onMoneyInvalidChange,
}: {
  type: PreviewBenefitUiType;
  reward: PreviewReward;
  currency: string;
  currencyLabel: string;
  currencyDecimals?: number;
  sellerId?: string;
  edition: PreviewEdition;
  matchedAvailable: boolean;
  locale: PreviewLocale;
  messages: PreviewMessages;
  onChange: (reward: PreviewReward) => void;
  scopeManaged?: boolean;
  scopeStatusText?: string;
  legacyReadonly?: boolean;
  itemScope?: import("./preview-model-item-scope.ts").PreviewItemScope;
  sellerPreviewId?: string | null;
  scopeState?: import("./preview-item-scope-resolution.ts").ItemScopeResolutionState;
  onMoneyInvalidChange?: (invalid: boolean) => void;
}) {
  const registry = useRegistryLocale();
  const m = promotionPreviewMessagesFor(registry.locale.culture);
  const bundleLabel = resolveRegistryFixtureLabel(PREVIEW_SHARED_BUNDLE.labels, registry, m.spBundle);

  const admit = (next: PreviewReward): PreviewReward => {
    if (next.kind === "line-target-price") {
      const ids = (next.design?.offerPrices ?? []).map((row) => row.offerId);
      return { ...next, target: { kind: "offer", ids } };
    }
    return next;
  };
  const update = (next: PreviewReward) => onChange(admit(next));
  const repeat = previewRewardRepeatable(reward)
    ? <PreviewRepeatControl reward={reward} onChange={update} />
    : null;
  const scopeNote = scopeManaged
    ? <p role="note" className="text-[11px] text-muted" data-testid="benefit-scope-managed">{m.benefitsScopeManagedHint}</p>
    : legacyReadonly
      ? <p role="note" className="rounded-lg border border-warning/40 bg-warning/5 p-2 text-[11px] text-warning" data-testid="benefit-legacy-target">{m.benefitsLegacyTargetNote}</p>
      : null;

  if (type === "percentage" && (reward.kind === "line-percentage" || reward.kind === "cart-percentage")) {
    return (
      <div className="space-y-3 text-start" data-testid="benefit-editor-percentage">
        <div className="max-w-xs">
          <PercentField id={`${reward.id}-percent`} label={m.percentDiscount} bps={reward.percentageBps}
            onChange={(bps) => onChange({ ...reward, percentageBps: bps } as PreviewReward)} />
        </div>
        {scopeNote}
      </div>
    );
  }

  if (type === "fixed" && (reward.kind === "line-fixed" || reward.kind === "cart-fixed")) {
    return (
      <div className="space-y-3 text-start" data-testid="benefit-editor-fixed">
        <PreviewFixedAmountField reward={reward} currencyLabel={currencyLabel} currencyDecimals={currencyDecimals} onInvalidChange={onMoneyInvalidChange} onChange={update} />
        <PreviewFixedValueFields reward={reward} onChange={update} combination={previewFixedCombinationAvailability(itemScope, scopeState)} />
        {scopeNote}
      </div>
    );
  }

  if (type === "set-price" && (reward.kind === "line-target-price" || reward.kind === "bundle-price")) {
    return (
      <div className="space-y-3" data-testid="benefit-editor-set-price">
        <PreviewSetPriceFields reward={reward} currency={currency} currencyLabel={currencyLabel} currencyDecimals={currencyDecimals} sellerId={sellerId} locale={locale} onInvalidChange={onMoneyInvalidChange} onChange={update}
          scopeManaged={scopeManaged} scopeStatusText={scopeStatusText} legacyReadonly={legacyReadonly} itemScope={itemScope} sellerPreviewId={sellerPreviewId} scopeState={scopeState} />
      </div>
    );
  }

  if (type === "tiered" && (reward.kind === "quantity-tier" || reward.kind === "spend-tier")) {
    return (
      <div data-testid="benefit-editor-tiered">
        <PreviewTierBenefitEditor reward={reward} currencyLabel={currencyLabel} currencyDecimals={currencyDecimals} itemScope={itemScope} scopeState={scopeState} onInvalidChange={onMoneyInvalidChange} onChange={update} />
      </div>
    );
  }

  if (type === "gift-product" && reward.kind === "gift-line") {
    return (
      <div data-testid="benefit-editor-gift-product">
        <PreviewGiftFields reward={reward} currency={currency} locale={locale} messages={messages} lockKind modeOverride="product" onChange={update} />
        {repeat}
      </div>
    );
  }

  if (type === "gift-bundle" && reward.kind === "gift-line") {
    return (
      <div className="space-y-3" data-testid="benefit-editor-gift-bundle">
        <Field id={`${reward.id}-bundle`} label={m.spBundlePick}>
          <Select value={reward.design?.giftBundleId ?? ""} data-testid="benefit-gift-bundle-select"
            onChange={(event) => onChange({ ...reward, giftMode: "pack", design: { ...reward.design, giftBundleId: event.target.value } })}>
            <option value="">{m.dash}</option>
            <option value={PREVIEW_SHARED_BUNDLE.id}>{bundleLabel} · {m.spVersion} {PREVIEW_SHARED_BUNDLE.version}</option>
          </Select>
        </Field>
        <PreviewGiftFields reward={reward} currency={currency} locale={locale} messages={messages} lockKind modeOverride="bundle" onChange={update} />
        {repeat}
      </div>
    );
  }

  if (type === "gift-choice" && reward.kind === "gift-line") {
    return (
      <div data-testid="benefit-editor-gift-choice">
        <PreviewGiftFields reward={reward} currency={currency} locale={locale} messages={messages} lockKind modeOverride="choice" onChange={update} />
        {repeat}
      </div>
    );
  }

  if (type === "shipping" && reward.kind === "shipping") {
    return <div data-testid="benefit-editor-shipping"><PreviewShippingFields reward={reward} locale={locale} messages={messages} currencyDecimals={currencyDecimals} onInvalidChange={onMoneyInvalidChange} onChange={update} /></div>;
  }

  if (type === "cashback" && reward.kind === "deferred-credit") {
    return (
      <div className="space-y-3" data-testid="benefit-editor-cashback">
        <PreviewCashbackFields reward={reward} currencyDecimals={currencyDecimals} onInvalidChange={onMoneyInvalidChange} onChange={update} />
        {scopeNote}
        {repeat}
      </div>
    );
  }

  if (type === "loyalty" && reward.kind === "loyalty-points") {
    return <div data-testid="benefit-editor-loyalty"><PreviewLoyaltyFields reward={reward} onChange={update} /></div>;
  }

  return <div className="space-y-2" data-testid="benefit-editor-legacy">
    <p role="note" className="rounded-lg border border-warning/40 bg-warning/5 p-3 text-xs text-warning">{m.legacyBenefitNote}</p>
  </div>;
}
