"use client";

/**
 * TOOBA-PROMOTION-P0 — پله‌های تعداد/مبلغ (پیش‌نمایش طراحی).
 *
 * هر پله: کران پایین و بالا با شامل/غیرشامل صریح، چند سود مستقل، تکرار اختیاری.
 * حالت «تمام مقدار» یا «فقط بخش هر پله»؛ هم‌پوشانی رد می‌شود و کمیت اعشاری پشتیبانی می‌شود.
 */

import { useState } from "react";
import { Badge, Button, Card, Checkbox, Field, Input, Select } from "../../../../design-system";
import {
  previewLineTotal,
  previewNewReward,
  previewNewTierRow,
  previewSelectLines,
  previewTierBenefits,
  previewTierForQuantity,
  previewTierForSpend,
  previewTierOverlaps,
  type PreviewCampaign,
  type PreviewCartFixture,
  type PreviewLocale,
  type PreviewReward,
  type PreviewTierBenefit,
  type PreviewTierMode,
  type PreviewTierRow,
} from "./preview-model.ts";
import { PREVIEW_OFFERS } from "./preview-fixtures.ts";
import { PreviewMultiChoice, previewChoiceOptions } from "./preview-choice.tsx";
import {
  formatPreviewMoney,
  formatPreviewNumber,
  formatPreviewPercent,
  previewRewardKindLabel,
  type PreviewMessages,
} from "./preview-i18n.ts";

type Basis = "quantity" | "subtotal";
type TierReward = Extract<PreviewReward, { kind: "quantity-tier" | "spend-tier" }>;

function parseNumber(text: string): number | null {
  const trimmed = text.trim();
  if (trimmed.length === 0) return null;
  const parsed = Number(trimmed);
  return Number.isFinite(parsed) ? parsed : null;
}

function bounds(tier: PreviewTierRow, basis: Basis) {
  return basis === "quantity"
    ? { from: tier.minQuantity, to: tier.maxQuantity, set: (from: number | null, to: number | null) => ({ minQuantity: from, maxQuantity: to, minSubtotalMinor: null, maxSubtotalMinor: null }) }
    : { from: tier.minSubtotalMinor, to: tier.maxSubtotalMinor, set: (from: number | null, to: number | null) => ({ minQuantity: null, maxQuantity: null, minSubtotalMinor: from, maxSubtotalMinor: to }) };
}

function defaultBenefit(kind: PreviewTierBenefit["kind"]): PreviewTierBenefit {
  if (kind === "percentage") return { kind, percentageBps: 500, amountMinor: null, giftOfferId: null, giftQty: null };
  if (kind === "fixed") return { kind, percentageBps: null, amountMinor: 100000, giftOfferId: null, giftQty: null };
  if (kind === "gift-pack") return { kind, percentageBps: null, amountMinor: null, giftOfferId: PREVIEW_OFFERS[0]?.id ?? null, giftQty: 1 };
  return { kind, percentageBps: null, amountMinor: null, giftOfferId: null, giftQty: 1, choices: [] };
}

function TierBenefitRow({
  benefit,
  index,
  scopeId,
  locale,
  messages,
  onChange,
  onRemove,
}: {
  benefit: PreviewTierBenefit;
  index: number;
  scopeId: string;
  locale: PreviewLocale;
  messages: PreviewMessages;
  onChange: (benefit: PreviewTierBenefit) => void;
  onRemove: () => void;
}) {
  return (
    <div className="grid gap-1.5 rounded-lg border border-border bg-surface p-2 sm:grid-cols-[8rem_1fr_auto] sm:items-end">
      <Field id={`${scopeId}-benefit-${index}-kind`} label={messages.benefitFamilyLabel}>
        <Select value={benefit.kind} onChange={(event) => onChange({ ...defaultBenefit(event.target.value as PreviewTierBenefit["kind"]) })}>
          <option value="percentage">{messages.benefitPercentage}</option>
          <option value="fixed">{messages.benefitFixedAmount}</option>
          <option value="gift-pack">{messages.benefitGiftBundle}</option>
          <option value="gift-choice">{messages.benefitGiftChoice}</option>
        </Select>
      </Field>
      {benefit.kind === "percentage" ? (
        <Field id={`${scopeId}-benefit-${index}-pct`} label={messages.percentage}>
          <Input
            type="number"
            inputMode="decimal"
            min={0}
            max={100}
            step={0.5}
            dir="ltr"
            value={benefit.percentageBps === null ? "" : String(benefit.percentageBps / 100)}
            onChange={(event) => {
              const parsed = Number(event.target.value);
              onChange({ ...benefit, percentageBps: Number.isFinite(parsed) && parsed >= 0 ? Math.round(parsed * 100) : null });
            }}
          />
        </Field>
      ) : null}
      {benefit.kind === "fixed" ? (
        <Field id={`${scopeId}-benefit-${index}-amount`} label={messages.amount}>
          <Input
            type="number"
            inputMode="numeric"
            min={0}
            step={1000}
            dir="ltr"
            value={benefit.amountMinor === null ? "" : String(benefit.amountMinor)}
            onChange={(event) => onChange({ ...benefit, amountMinor: parseNumber(event.target.value) })}
          />
        </Field>
      ) : null}
      {benefit.kind === "gift-pack" ? (
        <div className="grid gap-1.5 sm:grid-cols-2">
          <Field id={`${scopeId}-benefit-${index}-offer`} label={messages.giftOffer}>
            <Select value={benefit.giftOfferId ?? ""} onChange={(event) => onChange({ ...benefit, giftOfferId: event.target.value || null })}>
              <option value="">{messages.dash}</option>
              {PREVIEW_OFFERS.map((offer) => (
                <option key={offer.id} value={offer.id}>
                  {offer.labels[locale === "fa" ? "lang-fa" : "lang-en"] ?? offer.id}
                </option>
              ))}
            </Select>
          </Field>
          <Field id={`${scopeId}-benefit-${index}-qty`} label={messages.giftQty}>
            <Input type="number" inputMode="numeric" min={1} step={1} dir="ltr" value={String(benefit.giftQty ?? 1)} onChange={(event) => onChange({ ...benefit, giftQty: Math.max(1, Math.round(Number(event.target.value) || 1)) })} />
          </Field>
        </div>
      ) : null}
      {benefit.kind === "gift-choice" ? (
        <div className="grid gap-1.5">
          <PreviewMultiChoice
            label={messages.giftChoices}
            values={benefit.choices ?? []}
            options={previewChoiceOptions(PREVIEW_OFFERS, locale)}
            locale={locale}
            messages={messages}
            onChange={(choices) => onChange({ ...benefit, choices })}
          />
          <Field id={`${scopeId}-benefit-${index}-choose`} label={messages.giftChooseCount}>
            <Input type="number" inputMode="numeric" min={1} step={1} dir="ltr" value={String(benefit.giftQty ?? 1)} onChange={(event) => onChange({ ...benefit, giftQty: Math.max(1, Math.round(Number(event.target.value) || 1)) })} />
          </Field>
        </div>
      ) : null}
      <Button type="button" tone="ghost" className="px-2 text-[11px] text-danger" onClick={onRemove}>
        {messages.remove}
      </Button>
    </div>
  );
}

function TierRow({
  tier,
  basis,
  locale,
  messages,
  onChange,
  onRemove,
}: {
  tier: PreviewTierRow;
  basis: Basis;
  locale: PreviewLocale;
  messages: PreviewMessages;
  onChange: (tier: PreviewTierRow) => void;
  onRemove: () => void;
}) {
  const [newBenefitKind, setNewBenefitKind] = useState<PreviewTierBenefit["kind"]>("percentage");
  const range = bounds(tier, basis);
  const benefits = previewTierBenefits(tier);
  const step = basis === "quantity" ? 0.5 : 100000;
  const setBenefits = (next: PreviewTierBenefit[]) => onChange({ ...tier, benefits: next, percentageBps: null, fixedAmountMinor: null });
  return (
    <div className="space-y-2 rounded-lg border border-border p-2" data-testid={`promotion-preview-tier-${tier.id}`}>
      <div className="grid gap-1.5 sm:grid-cols-4 sm:items-end">
        <Field id={`tier-${tier.id}-lower`} label={messages.tierLower}>
          <Input
            type="number"
            inputMode="decimal"
            min={0}
            step={step}
            dir="ltr"
            value={range.from === null ? "" : String(range.from)}
            onChange={(event) => onChange({ ...tier, ...range.set(parseNumber(event.target.value), range.to) })}
          />
        </Field>
        <Field id={`tier-${tier.id}-upper`} label={messages.tierUpper}>
          <Input
            type="number"
            inputMode="decimal"
            min={0}
            step={step}
            dir="ltr"
            value={range.to === null ? "" : String(range.to)}
            placeholder={messages.tierUnbounded}
            onChange={(event) => onChange({ ...tier, ...range.set(range.from, parseNumber(event.target.value)) })}
          />
        </Field>
        <Checkbox label={messages.tierInclusive} checked={tier.includeMin !== false} onChange={(event) => onChange({ ...tier, includeMin: event.target.checked })} />
        <Checkbox label={`${messages.tierInclusive} (${messages.tierUpper})`} checked={tier.includeMax} onChange={(event) => onChange({ ...tier, includeMax: event.target.checked })} />
      </div>
      <div className="flex items-center justify-between gap-2">
        <p className="text-[11px] font-bold text-muted">{messages.tierBenefitsTitle}</p>
        <div className="flex flex-wrap items-end gap-1">
          <Select value={newBenefitKind} onChange={(event) => setNewBenefitKind(event.target.value as PreviewTierBenefit["kind"])} className="w-40" aria-label={messages.tierAddBenefit}>
            <option value="percentage">{messages.benefitPercentage}</option>
            <option value="fixed">{messages.benefitFixedAmount}</option>
            <option value="gift-pack">{messages.benefitGiftBundle}</option>
            <option value="gift-choice">{messages.benefitGiftChoice}</option>
          </Select>
          <Button type="button" tone="secondary" className="px-2 text-[11px]" onClick={() => setBenefits([...benefits, defaultBenefit(newBenefitKind)])}>
            {messages.tierAddBenefit}
          </Button>
          <Button type="button" tone="ghost" className="px-2 text-[11px] text-danger" onClick={onRemove}>
            {messages.remove}
          </Button>
        </div>
      </div>
      {benefits.length === 0 ? <p className="text-[11px] text-muted">{messages.tierNoBenefits}</p> : null}
      <div className="space-y-1.5">
        {benefits.map((benefit, index) => (
          <TierBenefitRow
            key={`${tier.id}-b-${index}`}
            benefit={benefit}
            index={index}
            scopeId={tier.id}
            locale={locale}
            messages={messages}
            onChange={(next) => setBenefits(benefits.map((item, itemIndex) => (itemIndex === index ? next : item)))}
            onRemove={() => setBenefits(benefits.filter((_, itemIndex) => itemIndex !== index))}
          />
        ))}
      </div>
      <p className="text-[11px] text-muted">
        {basis === "quantity"
          ? `${formatPreviewNumber(range.from ?? 0, locale)}${tier.includeMin === false ? ">" : "≥"} … ${range.to === null ? messages.tierUnbounded : `${tier.includeMax ? "≤" : "<"} ${formatPreviewNumber(range.to, locale)}`}`
          : `${formatPreviewMoney(range.from ?? 0, locale)}${tier.includeMin === false ? ">" : "≥"} … ${range.to === null ? messages.tierUnbounded : `${tier.includeMax ? "≤" : "<"} ${formatPreviewMoney(range.to, locale)}`}`}
      </p>
    </div>
  );
}

export function PreviewTierEditor({
  campaign,
  cart,
  locale,
  messages,
  onChange,
}: {
  campaign: PreviewCampaign;
  cart: PreviewCartFixture;
  locale: PreviewLocale;
  messages: PreviewMessages;
  onChange: (rewards: PreviewReward[]) => void;
}) {
  const tierRewards = campaign.rewards.filter((reward): reward is TierReward => reward.kind === "quantity-tier" || reward.kind === "spend-tier");
  const replaceReward = (reward: PreviewReward) => onChange(campaign.rewards.map((item) => (item.id === reward.id ? reward : item)));

  const appendTier = (reward: TierReward) => {
    const basis: Basis = reward.kind === "quantity-tier" ? "quantity" : "subtotal";
    const last = reward.tiers[reward.tiers.length - 1];
    const nextIndex = reward.tiers.length + 1;
    const lastHigh = last ? (basis === "quantity" ? last.maxQuantity ?? last.minQuantity : last.maxSubtotalMinor ?? last.minSubtotalMinor) : null;
    const next =
      basis === "quantity"
        ? previewNewTierRow(`${reward.id}-t${nextIndex}`, (lastHigh ?? 0) + 0.5, null)
        : previewNewTierRow(`${reward.id}-t${nextIndex}`, null, (lastHigh ?? 0) + 1_000_000);
    replaceReward({ ...reward, tiers: [...reward.tiers, { ...next, benefits: [defaultBenefit("percentage")], percentageBps: null, fixedAmountMinor: null }] });
  };

  const updateTier = (reward: TierReward, tierId: string, next: PreviewTierRow) =>
    replaceReward({ ...reward, tiers: reward.tiers.map((tier) => (tier.id === tierId ? next : tier)) });

  const removeTier = (reward: TierReward, tierId: string) =>
    replaceReward({ ...reward, tiers: reward.tiers.filter((tier) => tier.id !== tierId) });

  return (
    <section className="space-y-3" data-testid="promotion-preview-tiers">
      <div className="flex flex-wrap items-end justify-between gap-2">
        <div>
          <h2 className="text-lg font-black text-foreground">{messages.tiersTitle}</h2>
          <p className="mt-1 max-w-2xl text-xs text-muted">{messages.tiersSubtitle}</p>
        </div>
        <Badge tone={tierRewards.length > 0 ? "info" : "warning"}>
          {messages.tierCountQuantity.replace("{count}", String(tierRewards.filter((reward) => reward.kind === "quantity-tier").length))}
          {" · "}
          {messages.tierCountSpend.replace("{count}", String(tierRewards.filter((reward) => reward.kind === "spend-tier").length))}
        </Badge>
      </div>

      {tierRewards.length === 0 ? (
        <Card className="!p-3">
          <p className="text-xs text-muted">{messages.tierNoRewards}</p>
          <div className="mt-2 flex flex-wrap gap-2">
            <Button type="button" onClick={() => onChange([...campaign.rewards, previewNewReward("quantity-tier", `r-quantity-tier-${campaign.rewards.length + 1}`)])}>{messages.kindQuantityTier}</Button>
            <Button type="button" tone="secondary" onClick={() => onChange([...campaign.rewards, previewNewReward("spend-tier", `r-spend-tier-${campaign.rewards.length + 1}`)])}>{messages.kindSpendTier}</Button>
          </div>
        </Card>
      ) : null}

      {tierRewards.map((reward) => {
        const basis: Basis = reward.kind === "quantity-tier" ? "quantity" : "subtotal";
        const selectedLines = "target" in reward ? previewSelectLines(reward.target, cart.lines) : cart.lines;
        const quantity = selectedLines.reduce((sum, line) => sum + line.quantity, 0);
        const subtotal = selectedLines.reduce((sum, line) => sum + previewLineTotal(line), 0);
        const matched = basis === "quantity" ? previewTierForQuantity(reward.tiers, quantity) : previewTierForSpend(reward.tiers, subtotal);
        const overlap = reward.tiers.some((tier, index) => reward.tiers.slice(index + 1).some((other) => previewTierOverlaps(tier, other, basis)));
        const mode: PreviewTierMode = reward.mode ?? "all-units";
        return (
          <Card key={reward.id} className="!p-3" data-testid={`promotion-preview-tier-reward-${reward.id}`}>
            <div className="flex flex-wrap items-center justify-between gap-2">
              <h3 className="text-sm font-black text-foreground">{previewRewardKindLabel(reward.kind, locale)}</h3>
              <div className="flex flex-wrap items-center gap-1">
                <Badge tone={overlap ? "danger" : "success"}>{overlap ? messages.tierOverlap : messages.treeValid}</Badge>
                <Button type="button" tone="secondary" className="px-2 text-[11px]" onClick={() => appendTier(reward)}>{messages.tierAddRow}</Button>
              </div>
            </div>

            <div className="mt-2 grid gap-2 sm:grid-cols-4">
              <Field id={`tier-${reward.id}-mode`} label={messages.tierModeLabel}>
                <Select value={mode} onChange={(event) => replaceReward({ ...reward, mode: event.target.value as PreviewTierMode })}>
                  <option value="all-units">{messages.tierModeAllUnits}</option>
                  <option value="marginal">{messages.tierModeMarginal}</option>
                </Select>
              </Field>
              <Field id={`tier-${reward.id}-repeat-every`} label={messages.tierRepeatEvery}>
                <Input
                  type="number"
                  inputMode="decimal"
                  min={0}
                  step={0.5}
                  dir="ltr"
                  value={reward.repeatEvery === null || reward.repeatEvery === undefined ? "" : String(reward.repeatEvery)}
                  placeholder={messages.tierRepeatHint}
                  onChange={(event) => replaceReward({ ...reward, repeatEvery: parseNumber(event.target.value) })}
                />
              </Field>
              <Field id={`tier-${reward.id}-repeat-cap`} label={messages.tierRepeatCap}>
                <Input
                  type="number"
                  inputMode="numeric"
                  min={0}
                  step={1}
                  dir="ltr"
                  value={reward.repeatCap === null || reward.repeatCap === undefined ? "" : String(reward.repeatCap)}
                  placeholder={messages.tierRepeatHint}
                  onChange={(event) => {
                    const parsed = parseNumber(event.target.value);
                    replaceReward({ ...reward, repeatCap: parsed === null ? null : Math.max(0, Math.round(parsed)) });
                  }}
                />
              </Field>
              <Field id={`tier-${reward.id}-target`} label={messages.tierBasisQuantity}>
                <Input value={basis === "quantity" ? messages.tierBasisQuantity : messages.tierBasisSpend} readOnly dir="ltr" />
              </Field>
            </div>
            <p className="mt-1 text-[11px] text-muted">{messages.tierModeHint} · {messages.tierDecimalHint}</p>

            {overlap ? <p role="alert" className="mt-1 text-[11px] font-bold text-danger">{messages.tierOverlap}</p> : null}

            <div className="mt-2 space-y-2">
              {reward.tiers.map((tier) => (
                <TierRow
                  key={tier.id}
                  tier={tier}
                  basis={basis}
                  locale={locale}
                  messages={messages}
                  onChange={(next) => updateTier(reward, tier.id, next)}
                  onRemove={() => removeTier(reward, tier.id)}
                />
              ))}
            </div>

            <p className="mt-2 text-[11px] text-muted">
              {messages.tierCurrentCart.replace("{tier}", matched ? (basis === "quantity" ? formatPreviewNumber(matched.minQuantity ?? 0, locale) : formatPreviewMoney(matched.minSubtotalMinor ?? 0, locale)) : messages.dash)}
              {" · "}
              {messages.tierMatched}: {matched ? previewTierBenefits(matched).map((benefit) => (benefit.kind === "percentage" ? formatPreviewPercent(benefit.percentageBps ?? 0, locale) : benefit.kind === "fixed" ? formatPreviewMoney(benefit.amountMinor ?? 0, locale) : benefit.kind === "gift-pack" ? messages.benefitGiftBundle : messages.benefitGiftChoice)).join(" · ") || messages.dash : messages.dash}
            </p>
            <p className="text-[11px] text-muted">{messages.tierGapNote}</p>
          </Card>
        );
      })}

      {tierRewards.length > 0 ? (
        <div className="flex flex-wrap gap-2">
          <Button type="button" tone="secondary" className="px-2 text-[11px]" onClick={() => onChange([...campaign.rewards, previewNewReward("quantity-tier", `r-quantity-tier-${campaign.rewards.length + 1}`)])}>{messages.tierAddReward}</Button>
          <Button type="button" tone="ghost" className="px-2 text-[11px]" onClick={() => onChange([...campaign.rewards, previewNewReward("spend-tier", `r-spend-tier-${campaign.rewards.length + 1}`)])}>{messages.kindSpendTier}</Button>
        </div>
      ) : null}
      <p className="text-[11px] text-muted">{messages.nothingSaved}</p>
    </section>
  );
}
