"use client";

/**
 * TOOBA-PROMOTION-P0 — ویرایشگر «مزایای تخفیف» (پیش‌نمایش طراحی).
 *
 * نُه سود با زبان ساده ارائه می‌شوند؛ شکل هدیه (همان/متفاوت/پک/انتخاب) انتخاب‌گر است،
 * نه موتور دوم. هر قانون چند سود مستقل دارد و مقدارهای تکراری مجازند. سهم تأمین هر سود
 * فقط در زبانهٔ «تأمین مالی» ویرایش می‌شود و اینجا فقط خوانده می‌شود.
 */

import { useState } from "react";
import { Badge, Button, Card, Field, Input, Select, SearchableSelect } from "../../../../design-system";
import {
  PREVIEW_BENEFIT_FAMILIES,
  previewCloneReward,
  previewGiftMode,
  previewNewReward,
  previewRewardAffectsPayable,
  previewRewardBenefit,
  type PreviewBenefitFamily,
  type PreviewGiftMode,
  type PreviewLineSelector,
  type PreviewLocale,
  type PreviewReward,
  type PreviewRewardKind,
} from "./preview-model.ts";
import { PREVIEW_CATEGORIES, PREVIEW_OFFERS, previewFieldOptions } from "./preview-fixtures.ts";
import { PreviewMultiChoice, previewChoiceOptions } from "./preview-choice.tsx";
import {
  formatPreviewFundingSplit,
  formatPreviewMoney,
  formatPreviewNumber,
  formatPreviewPercent,
  previewRewardKindLabel,
  type PreviewMessages,
} from "./preview-i18n.ts";

type Family = PreviewBenefitFamily;

const FAMILY_KEYS = {
  percentage: "benefitPercentage",
  "fixed-amount": "benefitFixedAmount",
  "set-price": "benefitSetPrice",
  "gift-product": "benefitGiftProduct",
  "gift-bundle": "benefitGiftBundle",
  "gift-choice": "benefitGiftChoice",
  shipping: "benefitShipping",
  cashback: "benefitCashback",
  "loyalty-points": "benefitLoyaltyPoints",
} as const satisfies Record<Family, keyof PreviewMessages>;

const FAMILY_KINDS = {
  percentage: "line-percentage",
  "fixed-amount": "line-fixed",
  "set-price": "line-target-price",
  "gift-product": "gift-line",
  "gift-bundle": "gift-line",
  "gift-choice": "gift-line",
  shipping: "shipping",
  cashback: "deferred-credit",
  "loyalty-points": "loyalty-points",
} as const satisfies Record<Family, PreviewRewardKind>;

const TARGET_KINDS: readonly PreviewLineSelector["kind"][] = ["all", "offer", "category", "brand", "seller", "condition"];

const TARGET_LABEL_KEYS = {
  all: "targetAll",
  offer: "targetOffer",
  category: "targetCategory",
  brand: "targetBrand",
  seller: "targetSeller",
  condition: "targetCondition",
} as const satisfies Record<PreviewLineSelector["kind"], keyof PreviewMessages>;

const TARGET_FIELD = {
  offer: "offerId",
  category: "categoryId",
  brand: "brandId",
  seller: "sellerPartyId",
  all: "offerId",
} as const;

function rewardForFamily(family: Family, id: string): PreviewReward {
  const kind = FAMILY_KINDS[family];
  const base = previewNewReward(kind, id);
  if (base.kind !== "gift-line") return base;
  if (family === "gift-bundle") return { ...base, giftMode: "pack", components: [] };
  if (family === "gift-choice") return { ...base, giftMode: "choice", choices: [], chooseCount: 1 };
  return { ...base, giftMode: "different" };
}

function targetSummary(target: PreviewLineSelector, messages: PreviewMessages): string {
  if (target.kind === "all") return messages.targetAll;
  return messages[TARGET_LABEL_KEYS[target.kind]];
}

function valueSummary(reward: PreviewReward, locale: PreviewLocale, messages: PreviewMessages): string {
  switch (reward.kind) {
    case "line-percentage":
    case "cart-percentage":
      return formatPreviewPercent(reward.percentageBps, locale);
    case "line-fixed":
    case "cart-fixed":
      return formatPreviewMoney(reward.amountMinor, locale);
    case "line-target-price":
      return formatPreviewMoney(reward.priceMinor, locale);
    case "quantity-tier":
    case "spend-tier":
      return messages.tiersCount.replace("{count}", formatPreviewNumber(reward.tiers.length, locale));
    case "nth-item":
      return `${formatPreviewPercent(reward.percentageBps, locale)} · ${messages.nthN} ${formatPreviewNumber(reward.n, locale)}`;
    case "gift-line": {
      const mode = previewGiftMode(reward);
      const modeLabel = mode === "same" ? messages.giftSame : mode === "pack" ? messages.giftPackMode : mode === "choice" ? messages.giftChoiceMode : messages.giftDifferent;
      return `${modeLabel} · ${formatPreviewNumber(reward.giftQty, locale)}`;
    }
    case "bundle-price":
      return formatPreviewMoney(reward.priceMinor, locale);
    case "shipping":
      return reward.mode === "free" ? messages.shippingFree : reward.mode === "percentage" ? formatPreviewPercent(reward.percentageBps ?? 0, locale) : formatPreviewMoney(reward.amountMinor ?? 0, locale);
    case "deferred-credit":
      return reward.mode === "amount" ? formatPreviewMoney(reward.amountMinor ?? 0, locale) : formatPreviewPercent(reward.percentageBps ?? 0, locale);
    case "loyalty-points":
      return reward.mode === "multiplier" ? `×${formatPreviewNumber(reward.multiplier, locale)}` : formatPreviewNumber(reward.fixedPoints, locale);
    case "referral":
      return `${formatPreviewMoney(reward.referrerAmountMinor, locale)} / ${formatPreviewMoney(reward.refereeAmountMinor, locale)}`;
  }
}

function MinorField({ id, label, value, nullable, onChange }: { id: string; label: string; value: number | null; nullable?: boolean; onChange: (value: number | null) => void }) {
  return (
    <Field id={id} label={label}>
      <Input
        type="number"
        inputMode="numeric"
        min={0}
        step={1000}
        dir="ltr"
        value={value === null ? "" : String(value)}
        onChange={(event) => {
          const trimmed = event.target.value.trim();
          if (trimmed.length === 0) return onChange(nullable ? null : 0);
          const parsed = Number(trimmed);
          onChange(Number.isFinite(parsed) && parsed >= 0 ? parsed : nullable ? null : 0);
        }}
      />
    </Field>
  );
}

function BpsField({ id, label, bps, onChange }: { id: string; label: string; bps: number; onChange: (bps: number) => void }) {
  return (
    <Field id={id} label={label}>
      <Input
        type="number"
        inputMode="decimal"
        min={0}
        max={100}
        step={0.5}
        dir="ltr"
        value={String(bps / 100)}
        onChange={(event) => {
          const parsed = Number(event.target.value);
          onChange(Number.isFinite(parsed) && parsed >= 0 ? Math.round(parsed * 100) : 0);
        }}
      />
    </Field>
  );
}

function CountField({ id, label, value, min = 1, onChange }: { id: string; label: string; value: number; min?: number; onChange: (value: number) => void }) {
  return (
    <Field id={id} label={label}>
      <Input
        type="number"
        inputMode="numeric"
        min={min}
        step={1}
        dir="ltr"
        value={String(value)}
        onChange={(event) => {
          const parsed = Number(event.target.value);
          onChange(Number.isFinite(parsed) && parsed >= min ? Math.round(parsed) : min);
        }}
      />
    </Field>
  );
}

function TargetEditor({
  target,
  idPrefix,
  locale,
  messages,
  onChange,
}: {
  target: PreviewLineSelector;
  idPrefix: string;
  locale: PreviewLocale;
  messages: PreviewMessages;
  onChange: (target: PreviewLineSelector) => void;
}) {
  const field = target.kind === "all" || target.kind === "condition" ? "offerId" : TARGET_FIELD[target.kind];
  const options = field === "categoryId" ? PREVIEW_CATEGORIES : previewFieldOptions(field);
  return (
    <div className="grid gap-2">
      <Field id={`${idPrefix}-target-kind`} label={messages.rewardTarget}>
        <Select
          value={target.kind}
          onChange={(event) => {
            const kind = event.target.value as PreviewLineSelector["kind"];
            onChange(kind === "all" ? { kind: "all" } : kind === "condition" ? { kind: "condition", tree: { kind: "group", id: "target-condition", operator: "all", children: [] } } : { kind, ids: [] });
          }}
        >
          {TARGET_KINDS.map((kind) => (
            <option key={kind} value={kind}>
              {messages[TARGET_LABEL_KEYS[kind]]}
            </option>
          ))}
        </Select>
      </Field>
      {target.kind !== "all" && target.kind !== "condition" ? (
        <PreviewMultiChoice
          label={messages.rewardTarget}
          values={target.ids}
          options={previewChoiceOptions(options, locale)}
          locale={locale}
          messages={messages}
          onChange={(ids) => onChange({ kind: target.kind, ids })}
        />
      ) : null}
    </div>
  );
}

function GiftFields({ reward, locale, messages, onChange }: { reward: Extract<PreviewReward, { kind: "gift-line" }>; locale: PreviewLocale; messages: PreviewMessages; onChange: (reward: PreviewReward) => void }) {
  const mode = (reward.giftMode ?? previewGiftMode(reward) ?? "different") as PreviewGiftMode;
  const offerOptions = previewChoiceOptions(PREVIEW_OFFERS, locale);
  return (
    <div className="grid gap-2">
      <div className="grid gap-2 sm:grid-cols-3">
        <Field id={`${reward.id}-gift-mode`} label={messages.giftModeLabel}>
          <Select
            value={mode}
            onChange={(event) => {
              const next = event.target.value as PreviewGiftMode;
              onChange({
                ...reward,
                giftMode: next,
                choices: next === "choice" ? reward.choices ?? [] : undefined,
                chooseCount: next === "choice" ? reward.chooseCount ?? 1 : undefined,
                components: next === "pack" ? reward.components ?? [] : undefined,
              });
            }}
          >
            <option value="same">{messages.giftSame}</option>
            <option value="different">{messages.giftDifferent}</option>
            <option value="pack">{messages.giftPackMode}</option>
            <option value="choice">{messages.giftChoiceMode}</option>
          </Select>
        </Field>
        <CountField id={`${reward.id}-trigger`} label={messages.triggerQty} value={reward.triggerQty} onChange={(triggerQty) => onChange({ ...reward, triggerQty })} />
        <Field id={`${reward.id}-inventory`} label={messages.inventoryPolicy}>
          <Select value={reward.inventoryPolicy} onChange={(event) => onChange({ ...reward, inventoryPolicy: event.target.value as "reserve" | "skip-if-unavailable" })}>
            <option value="reserve">{messages.inventoryReserve}</option>
            <option value="skip-if-unavailable">{messages.inventorySkip}</option>
          </Select>
        </Field>
      </div>

      {mode === "choice" ? (
        <div className="grid gap-2 sm:grid-cols-[1fr_10rem]">
          <PreviewMultiChoice
            label={messages.giftChoices}
            values={reward.choices ?? []}
            options={offerOptions}
            locale={locale}
            messages={messages}
            onChange={(choices) => onChange({ ...reward, choices })}
          />
          <CountField id={`${reward.id}-choose`} label={messages.giftChooseCount} value={reward.chooseCount ?? 1} onChange={(chooseCount) => onChange({ ...reward, chooseCount })} />
        </div>
      ) : null}

      {mode === "pack" ? (
        <div className="space-y-2">
          <div className="flex items-center justify-between gap-2">
            <p className="text-[11px] font-bold text-muted">{messages.giftComponents}</p>
            <Button type="button" tone="secondary" className="px-2 text-[11px]" onClick={() => onChange({ ...reward, components: [...(reward.components ?? []), { offerId: PREVIEW_OFFERS[0]?.id ?? "", quantity: 1, unitPriceMinor: 0 }] })}>
              {messages.giftComponentAdd}
            </Button>
          </div>
          {(reward.components ?? []).length === 0 ? <p className="text-[11px] text-muted">{messages.scopeNone}</p> : null}
          {(reward.components ?? []).map((component, index) => (
            <div key={`${component.offerId}-${index}`} className="grid gap-1.5 rounded-lg border border-border p-2 sm:grid-cols-4">
              <Field id={`${reward.id}-component-${index}-offer`} label={messages.giftOffer}>
                <Select
                  value={component.offerId}
                  onChange={(event) =>
                    onChange({
                      ...reward,
                      components: (reward.components ?? []).map((item, itemIndex) => (itemIndex === index ? { ...item, offerId: event.target.value } : item)),
                    })
                  }
                >
                  <option value="">{messages.dash}</option>
                  {PREVIEW_OFFERS.map((offer) => (
                    <option key={offer.id} value={offer.id}>
                      {offer.labels[locale === "fa" ? "lang-fa" : "lang-en"] ?? offer.id}
                    </option>
                  ))}
                </Select>
              </Field>
              <CountField id={`${reward.id}-component-${index}-qty`} label={messages.giftComponentQty} value={component.quantity} onChange={(quantity) => onChange({ ...reward, components: (reward.components ?? []).map((item, itemIndex) => (itemIndex === index ? { ...item, quantity } : item)) })} />
              <MinorField id={`${reward.id}-component-${index}-price`} label={messages.giftComponentPrice} value={component.unitPriceMinor} onChange={(unitPriceMinor) => onChange({ ...reward, components: (reward.components ?? []).map((item, itemIndex) => (itemIndex === index ? { ...item, unitPriceMinor: unitPriceMinor ?? 0 } : item)) })} />
              <Button type="button" tone="ghost" className="self-end px-2 text-[11px] text-danger" onClick={() => onChange({ ...reward, components: (reward.components ?? []).filter((_, itemIndex) => itemIndex !== index) })}>
                {messages.remove}
              </Button>
            </div>
          ))}
        </div>
      ) : (
        <div className="grid gap-2 sm:grid-cols-3">
          <Field id={`${reward.id}-gift-offer`} label={messages.giftOffer}>
            <Select value={reward.giftVariantId} onChange={(event) => onChange({ ...reward, giftVariantId: event.target.value })}>
              <option value="">{messages.dash}</option>
              {PREVIEW_OFFERS.map((offer) => (
                <option key={offer.id} value={offer.id}>
                  {offer.labels[locale === "fa" ? "lang-fa" : "lang-en"] ?? offer.id}
                </option>
              ))}
            </Select>
          </Field>
          <CountField id={`${reward.id}-gift-qty`} label={messages.giftQty} value={reward.giftQty} onChange={(giftQty) => onChange({ ...reward, giftQty })} />
          <MinorField id={`${reward.id}-gift-price`} label={messages.giftComponentPrice} value={reward.giftUnitPriceMinor} onChange={(value) => onChange({ ...reward, giftUnitPriceMinor: value ?? 0 })} />
        </div>
      )}
      <p className="text-[11px] text-muted">{messages.giftModeHint}</p>
    </div>
  );
}

function RewardFields({ reward, locale, messages, onChange }: { reward: PreviewReward; locale: PreviewLocale; messages: PreviewMessages; onChange: (reward: PreviewReward) => void }) {
  switch (reward.kind) {
    case "line-percentage":
      return (
        <div className="grid gap-2 sm:grid-cols-2">
          <BpsField id={`${reward.id}-pct`} label={messages.percentage} bps={reward.percentageBps} onChange={(percentageBps) => onChange({ ...reward, percentageBps })} />
          <MinorField id={`${reward.id}-cap`} label={messages.cap} value={reward.capMinor} nullable onChange={(capMinor) => onChange({ ...reward, capMinor })} />
          <div className="sm:col-span-2">
            <TargetEditor target={reward.target} idPrefix={reward.id} locale={locale} messages={messages} onChange={(target) => onChange({ ...reward, target })} />
          </div>
        </div>
      );
    case "line-fixed":
      return (
        <div className="grid gap-2 sm:grid-cols-2">
          <MinorField id={`${reward.id}-amount`} label={messages.amount} value={reward.amountMinor} onChange={(amountMinor) => onChange({ ...reward, amountMinor: amountMinor ?? 0 })} />
          <MinorField id={`${reward.id}-cap`} label={messages.cap} value={reward.capMinor ?? null} nullable onChange={(capMinor) => onChange({ ...reward, capMinor })} />
          <div className="sm:col-span-2">
            <TargetEditor target={reward.target} idPrefix={reward.id} locale={locale} messages={messages} onChange={(target) => onChange({ ...reward, target })} />
          </div>
        </div>
      );
    case "line-target-price":
      return (
        <div className="grid gap-2 sm:grid-cols-2">
          <MinorField id={`${reward.id}-price`} label={messages.targetPrice} value={reward.priceMinor} onChange={(priceMinor) => onChange({ ...reward, priceMinor: priceMinor ?? 0 })} />
          <div className="sm:col-span-2">
            <TargetEditor target={reward.target} idPrefix={reward.id} locale={locale} messages={messages} onChange={(target) => onChange({ ...reward, target })} />
          </div>
        </div>
      );
    case "cart-fixed":
      return (
        <div className="grid gap-2 sm:grid-cols-2">
          <MinorField id={`${reward.id}-amount`} label={messages.amount} value={reward.amountMinor} onChange={(amountMinor) => onChange({ ...reward, amountMinor: amountMinor ?? 0 })} />
          <MinorField id={`${reward.id}-min`} label={messages.minSubtotal} value={reward.minSubtotalMinor} nullable onChange={(minSubtotalMinor) => onChange({ ...reward, minSubtotalMinor })} />
        </div>
      );
    case "cart-percentage":
      return (
        <div className="grid gap-2 sm:grid-cols-3">
          <BpsField id={`${reward.id}-pct`} label={messages.percentage} bps={reward.percentageBps} onChange={(percentageBps) => onChange({ ...reward, percentageBps })} />
          <MinorField id={`${reward.id}-cap`} label={messages.cap} value={reward.capMinor} nullable onChange={(capMinor) => onChange({ ...reward, capMinor })} />
          <MinorField id={`${reward.id}-min`} label={messages.minSubtotal} value={reward.minSubtotalMinor} nullable onChange={(minSubtotalMinor) => onChange({ ...reward, minSubtotalMinor })} />
        </div>
      );
    case "quantity-tier":
    case "spend-tier":
      return <p className="text-[11px] font-bold text-muted">{messages.tiersCount.replace("{count}", String(reward.tiers.length))} · {messages.editTiers}</p>;
    case "nth-item":
      return (
        <div className="grid gap-2 sm:grid-cols-3">
          <CountField id={`${reward.id}-n`} label={messages.nthN} value={reward.n} onChange={(n) => onChange({ ...reward, n })} />
          <Field id={`${reward.id}-selector`} label={messages.selector}>
            <Select value={reward.selector} onChange={(event) => onChange({ ...reward, selector: event.target.value as "cheapest" | "most-expensive" })}>
              <option value="cheapest">{messages.selectorCheapest}</option>
              <option value="most-expensive">{messages.selectorMostExpensive}</option>
            </Select>
          </Field>
          <BpsField id={`${reward.id}-pct`} label={messages.percentage} bps={reward.percentageBps} onChange={(percentageBps) => onChange({ ...reward, percentageBps })} />
          <div className="sm:col-span-3">
            <TargetEditor target={reward.target} idPrefix={reward.id} locale={locale} messages={messages} onChange={(target) => onChange({ ...reward, target })} />
          </div>
        </div>
      );
    case "gift-line":
      return (
        <div className="grid gap-2">
          <GiftFields reward={reward} locale={locale} messages={messages} onChange={onChange} />
          <TargetEditor target={reward.target} idPrefix={reward.id} locale={locale} messages={messages} onChange={(target) => onChange({ ...reward, target })} />
        </div>
      );
    case "bundle-price":
      return (
        <div className="grid gap-2 sm:grid-cols-2">
          <MinorField id={`${reward.id}-bundle-price`} label={messages.bundlePrice} value={reward.priceMinor} onChange={(priceMinor) => onChange({ ...reward, priceMinor: priceMinor ?? 0 })} />
          <Field id={`${reward.id}-completeness`} label={messages.bundleCompleteness}>
            <Select value={reward.completeness} onChange={(event) => onChange({ ...reward, completeness: event.target.value as "all-of" | "choose-n" })}>
              <option value="all-of">{messages.bundleAllOf}</option>
              <option value="choose-n">{messages.bundleChooseN}</option>
            </Select>
          </Field>
          {reward.completeness === "choose-n" ? <CountField id={`${reward.id}-choose`} label={messages.bundleChooseCount} value={reward.chooseCount ?? 1} onChange={(chooseCount) => onChange({ ...reward, chooseCount })} /> : null}
          <div className="sm:col-span-2">
            <PreviewMultiChoice
              label={messages.bundleOffers}
              values={reward.bundleOfferIds}
              options={previewChoiceOptions(PREVIEW_OFFERS, locale)}
              locale={locale}
              messages={messages}
              onChange={(bundleOfferIds) => onChange({ ...reward, bundleOfferIds })}
            />
          </div>
        </div>
      );
    case "shipping":
      return (
        <div className="grid gap-2 sm:grid-cols-3">
          <Field id={`${reward.id}-mode`} label={messages.shippingMode}>
            <Select value={reward.mode} onChange={(event) => onChange({ ...reward, mode: event.target.value as "free" | "percentage" | "fixed" })}>
              <option value="free">{messages.shippingFree}</option>
              <option value="percentage">{messages.shippingPercentage}</option>
              <option value="fixed">{messages.shippingFixed}</option>
            </Select>
          </Field>
          {reward.mode === "percentage" ? <BpsField id={`${reward.id}-pct`} label={messages.percentage} bps={reward.percentageBps ?? 0} onChange={(percentageBps) => onChange({ ...reward, percentageBps })} /> : null}
          {reward.mode === "fixed" ? <MinorField id={`${reward.id}-amount`} label={messages.amount} value={reward.amountMinor} onChange={(amountMinor) => onChange({ ...reward, amountMinor })} /> : null}
          <div className="sm:col-span-3">
            <PreviewMultiChoice
              label={messages.targetMethods}
              values={reward.targetMethods}
              options={previewChoiceOptions(previewFieldOptions("shippingMethod"), locale)}
              locale={locale}
              messages={messages}
              onChange={(targetMethods) => onChange({ ...reward, targetMethods })}
            />
          </div>
        </div>
      );
    case "deferred-credit":
      return (
        <div className="grid gap-2 sm:grid-cols-3">
          <Field id={`${reward.id}-mode`} label={messages.pointsMode}>
            <Select value={reward.mode} onChange={(event) => onChange({ ...reward, mode: event.target.value as "amount" | "percentage" })}>
              <option value="amount">{messages.amount}</option>
              <option value="percentage">{messages.percentage}</option>
            </Select>
          </Field>
          {reward.mode === "amount" ? <MinorField id={`${reward.id}-amount`} label={messages.amount} value={reward.amountMinor} onChange={(amountMinor) => onChange({ ...reward, amountMinor })} /> : <BpsField id={`${reward.id}-pct`} label={messages.percentage} bps={reward.percentageBps ?? 0} onChange={(percentageBps) => onChange({ ...reward, percentageBps })} />}
          <Field id={`${reward.id}-destination`} label={messages.destination}>
            <Select value={reward.destination} onChange={(event) => onChange({ ...reward, destination: event.target.value as "wallet" | "gift-card" })}>
              <option value="wallet">{messages.destinationWallet}</option>
              <option value="gift-card">{messages.destinationGiftCard}</option>
            </Select>
          </Field>
        </div>
      );
    case "loyalty-points":
      return (
        <div className="grid gap-2 sm:grid-cols-2">
          <Field id={`${reward.id}-mode`} label={messages.pointsMode}>
            <Select value={reward.mode} onChange={(event) => onChange({ ...reward, mode: event.target.value as "multiplier" | "fixed" })}>
              <option value="multiplier">{messages.pointsMultiplier}</option>
              <option value="fixed">{messages.pointsFixed}</option>
            </Select>
          </Field>
          {reward.mode === "multiplier" ? (
            <Field id={`${reward.id}-multiplier`} label={messages.pointsMultiplier}>
              <Input type="number" inputMode="decimal" min={1} step={0.5} dir="ltr" value={String(reward.multiplier)} onChange={(event) => {
                const parsed = Number(event.target.value);
                onChange({ ...reward, multiplier: Number.isFinite(parsed) && parsed > 0 ? parsed : 1 });
              }} />
            </Field>
          ) : (
            <CountField id={`${reward.id}-points`} label={messages.pointsFixed} value={reward.fixedPoints} onChange={(fixedPoints) => onChange({ ...reward, fixedPoints })} />
          )}
        </div>
      );
    case "referral":
      return (
        <div className="grid gap-2 sm:grid-cols-2">
          <MinorField id={`${reward.id}-referrer`} label={messages.referrerAmount} value={reward.referrerAmountMinor} onChange={(referrerAmountMinor) => onChange({ ...reward, referrerAmountMinor: referrerAmountMinor ?? 0 })} />
          <MinorField id={`${reward.id}-referee`} label={messages.refereeAmount} value={reward.refereeAmountMinor} onChange={(refereeAmountMinor) => onChange({ ...reward, refereeAmountMinor: refereeAmountMinor ?? 0 })} />
        </div>
      );
  }
}

export function PreviewRewardEditor({
  rewards,
  locale,
  messages,
  onChange,
}: {
  rewards: readonly PreviewReward[];
  locale: PreviewLocale;
  messages: PreviewMessages;
  onChange: (rewards: PreviewReward[]) => void;
}) {
  const [expandedId, setExpandedId] = useState<string | null>(null);
  const fa = locale === "fa";

  const replace = (reward: PreviewReward) => onChange(rewards.map((item) => (item.id === reward.id ? reward : item)));
  const nextId = (): string => {
    let index = rewards.length + 1;
    while (rewards.some((reward) => reward.id === `r-${index}`)) index += 1;
    return `r-${index}`;
  };

  return (
    <section className="space-y-3" data-testid="promotion-preview-rewards">
      <div className="flex flex-wrap items-end justify-between gap-2">
        <div>
          <h2 className="text-lg font-black text-foreground">{messages.rewardsTitle}</h2>
          <p className="mt-1 max-w-2xl text-xs text-muted">{messages.rewardsSubtitle}</p>
        </div>
        <Badge tone={rewards.length > 0 ? "info" : "warning"}>{messages.rewardCount.replace("{count}", String(rewards.length))}</Badge>
      </div>

      {rewards.length === 0 ? (
        <Card className="!p-3">
          <p className="text-xs text-muted">{messages.rewardListEmpty}</p>
        </Card>
      ) : null}

      <div className="space-y-2">
        {rewards.map((reward, index) => {
          const family = previewRewardBenefit(reward);
          const expanded = expandedId === reward.id;
          return (
            <Card key={reward.id} className="!p-3" data-testid={`promotion-preview-reward-${reward.id}`}>
              <div className="flex flex-wrap items-start justify-between gap-2">
                <div className="min-w-0">
                  <div className="flex flex-wrap items-center gap-1">
                    <span className="inline-flex h-5 w-5 items-center justify-center rounded-full bg-primary text-[11px] font-black text-primary-foreground">{index + 1}</span>
                    <h3 className="text-sm font-black text-foreground">{family ? messages[FAMILY_KEYS[family]] : previewRewardKindLabel(reward.kind, locale)}</h3>
                    <Badge tone={previewRewardAffectsPayable(reward.kind) ? "success" : "neutral"}>{previewRewardAffectsPayable(reward.kind) ? messages.rewardPayable : messages.rewardPostOrder}</Badge>
                  </div>
                  <p className="mt-1 text-[11px] text-muted">
                    {messages.valueLabel}: <span className="font-bold text-foreground">{valueSummary(reward, locale, messages)}</span>
                    {" · "}
                    {messages.rewardTarget}: {"target" in reward ? targetSummary(reward.target, messages) : messages.dash}
                  </p>
                  <p className="text-[11px] text-muted">{messages.fundingSplit}: {formatPreviewFundingSplit(reward.funding, locale)}</p>
                </div>
                <div className="flex flex-wrap items-center gap-1">
                  <Button type="button" tone="ghost" className="px-2 text-xs" aria-expanded={expanded} onClick={() => setExpandedId(expanded ? null : reward.id)} data-testid={`promotion-preview-reward-toggle-${reward.id}`}>
                    {expanded ? messages.close : messages.editBenefit}
                  </Button>
                  <Button type="button" tone="ghost" className="px-2 text-[11px]" onClick={() => { const id = nextId(); onChange([...rewards, { ...previewCloneReward(reward), id }]); setExpandedId(id); }}>
                    {messages.duplicateReward}
                  </Button>
                  <Button type="button" tone="ghost" className="px-2 text-[11px] text-danger" onClick={() => onChange(rewards.filter((item) => item.id !== reward.id))}>
                    {messages.removeReward}
                  </Button>
                </div>
              </div>

              {expanded ? (
                <div className="mt-2 space-y-2 border-t border-border pt-2">
                  <RewardFields reward={reward} locale={locale} messages={messages} onChange={replace} />
                  <p className="text-[11px] text-muted">{messages.fundingReadonly}</p>
                </div>
              ) : null}
            </Card>
          );
        })}
      </div>

      <div className="rounded-lg border border-dashed border-border p-2">
        <div className="flex flex-wrap items-end gap-2">
          <div className="min-w-0 flex-1">
            <span className="mb-1 block text-[11px] font-bold text-muted">{messages.benefitPickerLabel}</span>
            <SearchableSelect
              label={messages.benefitPickerLabel}
              placeholder={fa ? "جستجوی سود" : "Search a benefit"}
              searchLabel={fa ? "جستجو" : "Search"}
              emptyLabel={messages.choiceEmpty}
              fitViewport
              value=""
              options={PREVIEW_BENEFIT_FAMILIES.map((family) => ({ value: family, label: messages[FAMILY_KEYS[family]] }))}
              onChange={(family) => {
                const id = nextId();
                onChange([...rewards, rewardForFamily(family as Family, id)]);
                setExpandedId(id);
              }}
              testId="promotion-preview-add-reward"
            />
          </div>
          <span className="pb-2 text-[11px] text-muted">{messages.nothingSaved}</span>
        </div>
        <p className="mt-1 text-[11px] text-muted">{messages.fundingPerBenefitNote}</p>
      </div>
    </section>
  );
}
