"use client";

/**
 * TOOBA-S11-A FINAL UI PREVIEW — Benefits tab (design only).
 * Nine families, multiple benefits per independent rule, explicit targets, approved price bases,
 * shared catalog bundle, explicit gifts (no automatic same-item mode), type-specific repetition.
 */

import { useMemo, useState } from "react";
import { Badge, Button, Card, Field, Input, Select } from "../../../../design-system";
import { useRegistryLocale } from "../../../../lib/i18n/locale-context.tsx";
import { promotionPreviewMessagesFor, promotionPreviewText } from "../../../../lib/i18n/promotion-preview-messages.ts";
import type { PreviewEdition } from "./preview-model-final-preview.ts";
import { previewBenefitDesignIssues, previewLegacySameGift, previewRewardRepeatable, previewRewardTargetMode } from "./preview-model-final-preview.ts";
import { previewCloneReward } from "./preview-model-campaign.ts";
import { previewNewReward, type PreviewBenefitFamily, type PreviewReward } from "./preview-model-rewards.ts";
import { previewBenefitIssues } from "./preview-model-benefit-status.ts";
import { PreviewBenefitTarget, PreviewFixedValueFields } from "./preview-benefit-targets.tsx";
import {
  PreviewCashbackFields, PreviewGiftFields, PreviewLoyaltyFields, PreviewRepeatControl, PreviewSetPriceFields, PreviewShippingFields,
} from "./preview-benefit-fields.tsx";
import { formatPreviewFundingSplit, formatPreviewMoney, formatPreviewPercent, type PreviewMessages } from "./preview-i18n.ts";
import type { PreviewLocale } from "./preview-model.ts";

type Family = PreviewBenefitFamily;

const FAMILY_KIND: Record<Family, PreviewReward["kind"]> = {
  percentage: "line-percentage",
  "fixed-amount": "line-fixed",
  "set-price": "line-target-price",
  "gift-product": "gift-line",
  "gift-bundle": "gift-line",
  "gift-choice": "gift-line",
  shipping: "shipping",
  cashback: "deferred-credit",
  "loyalty-points": "loyalty-points",
};

const FAMILY_KEY = {
  percentage: "familyPercentage",
  "fixed-amount": "familyFixed",
  "set-price": "familySetPrice",
  "gift-product": "familyGiftProduct",
  "gift-bundle": "familyGiftBundle",
  "gift-choice": "familyGiftChoice",
  shipping: "familyShipping",
  cashback: "familyCashback",
  "loyalty-points": "familyLoyalty",
} as const;

function familyOf(reward: PreviewReward): Family {
  if (reward.kind === "gift-line") {
    if (reward.giftMode === "pack" || reward.design?.giftBundleId) return "gift-bundle";
    if (reward.giftMode === "choice" || (reward.design?.choiceOptions?.length ?? 0) > 0) return "gift-choice";
    return "gift-product";
  }
  switch (reward.kind) {
    case "line-percentage":
    case "cart-percentage":
    case "quantity-tier":
    case "spend-tier":
    case "nth-item":
      return "percentage";
    case "line-fixed":
    case "cart-fixed":
      return "fixed-amount";
    case "line-target-price":
    case "bundle-price":
      return "set-price";
    case "shipping":
      return "shipping";
    case "deferred-credit":
      return "cashback";
    case "loyalty-points":
      return "loyalty-points";
    default:
      return "fixed-amount";
  }
}

function rewardForFamily(family: Family, id: string): PreviewReward {
  const base = previewNewReward(FAMILY_KIND[family], id);
  if (family === "gift-bundle" && base.kind === "gift-line") return { ...base, giftMode: "pack", design: { ...base.design, giftBundleId: "bundle-combo-shared-1" } };
  if (family === "gift-choice" && base.kind === "gift-line") return { ...base, giftMode: "choice", design: { ...base.design, choiceOptions: [] } };
  if (family === "gift-product" && base.kind === "gift-line") return { ...base, giftMode: "different" };
  if (family === "set-price" && base.kind === "line-target-price") return { ...base, design: { ...base.design, targetMode: "selected", offerPrices: [] } };
  if (family === "percentage" && base.kind === "line-percentage") return { ...base, design: { ...base.design, targetMode: "selected" } };
  if (family === "fixed-amount" && base.kind === "line-fixed") return { ...base, design: { ...base.design, targetMode: "selected", amountBasis: "total" } };
  if (family === "cashback" && base.kind === "deferred-credit") return { ...base, design: { ...base.design, targetMode: "selected" } };
  return base;
}

function summary(reward: PreviewReward, locale: PreviewLocale, currency: string, messages: PreviewMessages): string {
  switch (reward.kind) {
    case "line-percentage":
    case "cart-percentage": return formatPreviewPercent(reward.percentageBps, locale);
    case "line-fixed":
    case "cart-fixed": return formatPreviewMoney(reward.amountMinor, locale);
    case "line-target-price": return formatPreviewMoney(reward.priceMinor, locale);
    case "bundle-price": return formatPreviewMoney(reward.priceMinor, locale);
    case "gift-line": return String(reward.giftQty);
    case "shipping": return reward.mode === "free" ? messages.shippingFree : reward.mode === "percentage" ? formatPreviewPercent(reward.percentageBps ?? 0, locale) : formatPreviewMoney(reward.amountMinor ?? 0, locale);
    case "deferred-credit": return reward.mode === "amount" ? formatPreviewMoney(reward.amountMinor ?? 0, locale) : formatPreviewPercent(reward.percentageBps ?? 0, locale);
    case "loyalty-points": return reward.mode === "fixed" ? `${reward.fixedPoints}` : `${reward.design?.pointsPerIncrement ?? 10} / ${reward.design?.incrementMinor ?? 100_000}`;
    default: return currency;
  }
}

export function PreviewRewardEditor({
  rewards, locale, messages, currency = "IRR", edition = "marketplace-platform", matchedAvailable = true, onChange,
}: {
  rewards: readonly PreviewReward[];
  locale: PreviewLocale;
  messages: PreviewMessages;
  currency?: string;
  edition?: PreviewEdition;
  matchedAvailable?: boolean;
  onChange: (rewards: PreviewReward[]) => void;
}) {
  const registry = useRegistryLocale();
  const m = promotionPreviewMessagesFor(registry.locale.culture);
  const [expandedId, setExpandedId] = useState<string | null>(null);
  const [family, setFamily] = useState<Family>("percentage");
  const benefitIssues = previewBenefitIssues(rewards);
  const designIssues = rewards.flatMap((reward) => previewBenefitDesignIssues(reward).map((issue) => `${reward.id}:${issue}`));
  const families = Object.keys(FAMILY_KEY) as Family[];

  const replace = (reward: PreviewReward) => onChange(rewards.map((item) => (item.id === reward.id ? reward : item)));
  const nextId = (): string => {
    let index = rewards.length + 1;
    while (rewards.some((reward) => reward.id === `r-${index}`)) index += 1;
    return `r-${index}`;
  };

  const fieldsFor = (reward: PreviewReward) => {
    const familyOfReward = familyOf(reward);
    const common = (
      <PreviewRepeatControl reward={reward} onChange={replace} />
    );
    switch (familyOfReward) {
      case "percentage":
        return (
          <div className="space-y-2">
            <PreviewBenefitsPercent reward={reward} onChange={replace} />
            <PreviewBenefitTarget reward={reward} edition={edition} matchedAvailable={matchedAvailable} locale={locale} messages={messages} onChange={replace} />
            {common}
          </div>
        );
      case "fixed-amount":
        return (
          <div className="space-y-2">
            <PreviewBenefitTarget reward={reward} edition={edition} matchedAvailable={matchedAvailable} locale={locale} messages={messages} onChange={replace} />
            <PreviewFixedValueFields reward={reward} currencyLabel={currency} onChange={replace} />
            {common}
          </div>
        );
      case "set-price":
        return (
          <div className="space-y-2">
            <PreviewSetPriceFields reward={reward} currency={currency} locale={locale} onChange={replace} />
            {common}
          </div>
        );
      case "gift-product":
      case "gift-bundle":
      case "gift-choice":
        return reward.kind === "gift-line" ? (
          <div className="space-y-2">
            <PreviewGiftFields reward={reward} currency={currency} locale={locale} messages={messages} onChange={replace} />
            {common}
          </div>
        ) : null;
      case "shipping":
        return reward.kind === "shipping" ? (
          <div className="space-y-2">
            <PreviewShippingFields reward={reward} locale={locale} messages={messages} onChange={replace} />
            {common}
          </div>
        ) : null;
      case "cashback":
        return reward.kind === "deferred-credit" ? (
          <div className="space-y-2">
            <PreviewBenefitTarget reward={reward} edition={edition} matchedAvailable={matchedAvailable} locale={locale} messages={messages} onChange={replace} />
            <PreviewCashbackFields reward={reward} onChange={replace} />
            {common}
          </div>
        ) : null;
      case "loyalty-points":
        return reward.kind === "loyalty-points" ? (
          <div className="space-y-2">
            <PreviewLoyaltyFields reward={reward} onChange={replace} />
            {common}
          </div>
        ) : null;
    }
  };

  return (
    <section className="space-y-3" data-testid="promotion-preview-rewards">
      <div className="flex flex-wrap items-end justify-between gap-2">
        <div>
          <h2 className="text-lg font-black text-foreground">{m.sampleBadge}</h2>
          <p className="mt-1 max-w-2xl text-xs text-muted">{m.sampleNote}</p>
        </div>
        <span data-testid="promotion-preview-benefit-count">
          <Badge tone={benefitIssues.length || designIssues.length ? "warning" : "success"}>
            {promotionPreviewText(m.validationIssues, { count: String(benefitIssues.length + designIssues.length) })}
          </Badge>
        </span>
      </div>

      {rewards.length === 0 ? <Card className="!p-3"><p className="text-xs text-muted">{m.issueNoBenefits}</p></Card> : null}

      <div className="space-y-2">
        {rewards.map((reward, index) => {
          const fam = familyOf(reward);
          const expanded = expandedId === reward.id;
          const issues = previewBenefitDesignIssues(reward);
          return (
            <Card key={reward.id} className="!p-3" data-testid={`promotion-preview-reward-${reward.id}`}>
              <div className="flex flex-wrap items-start justify-between gap-2">
                <div className="min-w-0">
                  <div className="flex flex-wrap items-center gap-1">
                    <span className="inline-flex h-5 w-5 items-center justify-center rounded-full bg-primary text-[11px] font-black text-primary-foreground">{index + 1}</span>
                    <h3 className="text-sm font-black text-foreground">{m[FAMILY_KEY[fam]]}</h3>
                    <Badge tone={reward.kind === "deferred-credit" || reward.kind === "loyalty-points" || reward.kind === "gift-line" ? "neutral" : "success"}>
                      {reward.kind === "deferred-credit" ? m.cbFuture : reward.kind === "loyalty-points" ? m.lpDeferred : reward.kind === "gift-line" ? m.familyGiftProduct : reward.kind === "shipping" ? m.familyShipping : m.amountValue}
                    </Badge>
                    {previewLegacySameGift(reward) ? <Badge tone="danger">{m.pendingShort}</Badge> : null}
                    {issues.length > 0 ? <Badge tone="warning">{m.pendingShort}</Badge> : null}
                  </div>
                  <p className="mt-1 text-[11px] text-muted">
                    {m.targetSummary}: {previewRewardTargetMode(reward) === "cart" ? m.targetCartPlatform : previewRewardTargetMode(reward) === "matched" ? m.targetMatched : m.targetSelected}
                    {" · "}
                    {summary(reward, locale, currency, messages)}
                    {" · "}
                    {formatPreviewFundingSplit(reward.funding, locale)}
                  </p>
                </div>
                <div className="flex flex-wrap items-center gap-1">
                  <Button type="button" tone="ghost" className="px-2 text-xs" aria-expanded={expanded} onClick={() => setExpandedId(expanded ? null : reward.id)} data-testid={`promotion-preview-reward-toggle-${reward.id}`}>
                    {expanded ? messages.close : messages.editBenefit}
                  </Button>
                  <Button type="button" tone="ghost" className="px-2 text-[11px]" onClick={() => { const id = nextId(); onChange([...rewards, { ...previewCloneReward(reward), id }]); setExpandedId(id); }}>{messages.duplicateReward}</Button>
                  <Button type="button" tone="ghost" className="px-2 text-[11px] text-danger" onClick={() => onChange(rewards.filter((item) => item.id !== reward.id))}>{messages.removeReward}</Button>
                </div>
              </div>
              {expanded ? <div className="mt-2 border-t border-border pt-2">{fieldsFor(reward)}</div> : null}
            </Card>
          );
        })}
      </div>

      <Card className="!p-3" data-testid="promotion-preview-benefit-add">
        <div className="flex flex-wrap items-end gap-2">
          <Field id="preview-benefit-family" label={m.add}>
            <Select value={family} data-testid="promotion-preview-benefit-family" onChange={(event) => setFamily(event.target.value as Family)}>
              {families.map((item) => <option key={item} value={item}>{m[FAMILY_KEY[item]]}</option>)}
            </Select>
          </Field>
          <Button type="button" tone="secondary" className="min-h-9 px-2 text-xs" data-testid="promotion-preview-benefit-add-button"
            onClick={() => { const id = nextId(); onChange([...rewards, rewardForFamily(family, id)]); setExpandedId(id); }}>
            {m.add}
          </Button>
        </div>
        <p className="mt-2 text-[11px] text-muted">{m.sequenceText}</p>
      </Card>
    </section>
  );
}

function PreviewBenefitsPercent({ reward, onChange }: { reward: PreviewReward; onChange: (reward: PreviewReward) => void }) {
  const registry = useRegistryLocale();
  const m = promotionPreviewMessagesFor(registry.locale.culture);
  const bps = reward.kind === "line-percentage" || reward.kind === "cart-percentage" ? reward.percentageBps : 0;
  return (
    <Field id={`${reward.id}-percent`} label={m.percentValue}>
      <Input type="number" inputMode="decimal" min={0} max={100} step={0.5} dir="ltr" data-testid={`${reward.id}-percent-input`} value={String(bps / 100)}
        onChange={(event) => onChange({ ...reward, percentageBps: Math.max(0, Math.min(100, Number(event.target.value) || 0)) * 100 } as PreviewReward)} />
    </Field>
  );
}
