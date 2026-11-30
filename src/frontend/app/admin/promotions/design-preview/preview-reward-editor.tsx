"use client";

/**
 * TOOBA-PROMOTION-P0 — ویرایشگر مجموعهٔ پاداش (پیش‌نمایش طراحی).
 *
 * هر کمپین ۱..n پاداش دارد و هر پاداش مستقل است: نوع، پارامترهای همان نوع و سهم تأمین خودش.
 * افزودن/حذف/تکثیر پاداش و تغییر نوع، همه در حافظهٔ همین صفحه انجام می‌شود.
 */

import { useState } from "react";
import { Badge, Button, Card, Checkbox, Field, Input, Select } from "../../../../design-system";
import {
  PREVIEW_REWARD_KINDS,
  previewNewReward,
  previewCloneReward,
  previewRewardAffectsPayable,
  type PreviewCampaign,
  type PreviewLineSelector,
  type PreviewLocale,
  type PreviewReward,
  type PreviewRewardKind,
} from "./preview-model.ts";
import { PREVIEW_OFFERS, previewFieldOptions } from "./preview-fixtures.ts";
import { formatPreviewFundingSplit, previewOptionLabel, previewRewardKindLabel, type PreviewMessages } from "./preview-i18n.ts";
import { PreviewOptionChecks } from "./preview-rule-builder.tsx";

type TargetKind = PreviewLineSelector["kind"];

const TARGET_KINDS: readonly TargetKind[] = ["all", "offer", "category", "brand", "seller"];

const TARGET_LABEL_KEYS = {
  all: "targetAll",
  offer: "targetOffer",
  category: "targetCategory",
  brand: "targetBrand",
  seller: "targetSeller",
  condition: "targetCondition",
} as const satisfies Record<TargetKind, keyof PreviewMessages>;

const TARGET_FIELD = {
  offer: "offerId",
  category: "categoryId",
  brand: "brandId",
  seller: "sellerPartyId",
  all: "offerId",
} as const;

function TargetEditor({
  target,
  locale,
  messages,
  onChange,
}: {
  target: PreviewLineSelector;
  locale: PreviewLocale;
  messages: PreviewMessages;
  onChange: (target: PreviewLineSelector) => void;
}) {
  return (
    <div className="grid gap-2">
      <div className="grid gap-2 sm:grid-cols-2">
        <Field id={`target-kind-${target.kind}`} label={messages.rewardTarget}>
          <Select
            value={target.kind}
            onChange={(event) => {
              const kind = event.target.value as TargetKind;
              onChange(
                kind === "all"
                  ? { kind: "all" }
                  : kind === "condition"
                    ? { kind: "condition", tree: { kind: "group", id: `target-${target.kind}`, operator: "all", children: [] } }
                    : { kind, ids: [] },
              );
            }}
          >
            {TARGET_KINDS.map((kind) => (
              <option key={kind} value={kind}>
                {messages[TARGET_LABEL_KEYS[kind]]}
              </option>
            ))}
          </Select>
        </Field>
        <p className="self-end pb-2 text-[11px] text-muted">{messages.targetIds}</p>
      </div>
      {target.kind !== "all" && target.kind !== "condition" ? (
        <PreviewOptionChecks
          field={TARGET_FIELD[target.kind]}
          values={target.ids}
          locale={locale}
          messages={messages}
          onChange={(ids) => onChange({ kind: target.kind, ids })}
        />
      ) : null}
    </div>
  );
}

function BpsField({
  id,
  label,
  bps,
  messages,
  onChange,
}: {
  id: string;
  label: string;
  bps: number;
  messages: PreviewMessages;
  onChange: (bps: number) => void;
}) {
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
      <span className="sr-only">{messages.percentUnit}</span>
    </Field>
  );
}

function MinorField({
  id,
  label,
  value,
  nullable,
  messages,
  onChange,
}: {
  id: string;
  label: string;
  value: number | null;
  nullable?: boolean;
  messages: PreviewMessages;
  onChange: (value: number | null) => void;
}) {
  return (
    <Field id={id} label={label} hint={messages.leafNumberHintMoney}>
      <Input
        type="number"
        inputMode="numeric"
        min={0}
        step={1000}
        dir="ltr"
        value={value === null ? "" : String(value)}
        placeholder={nullable ? messages.noCap : "0"}
        onChange={(event) => {
          const trimmed = event.target.value.trim();
          if (trimmed.length === 0) {
            onChange(nullable ? null : 0);
            return;
          }
          const parsed = Number(trimmed);
          onChange(Number.isFinite(parsed) && parsed >= 0 ? parsed : nullable ? null : 0);
        }}
      />
    </Field>
  );
}

function CountField({
  id,
  label,
  value,
  messages,
  onChange,
}: {
  id: string;
  label: string;
  value: number;
  messages: PreviewMessages;
  onChange: (value: number) => void;
}) {
  return (
    <Field id={id} label={label} hint={messages.leafNumberHintCount}>
      <Input
        type="number"
        inputMode="numeric"
        min={1}
        step={1}
        dir="ltr"
        value={String(value)}
        onChange={(event) => {
          const parsed = Number(event.target.value);
          onChange(Number.isFinite(parsed) && parsed >= 1 ? Math.round(parsed) : 1);
        }}
      />
    </Field>
  );
}

function RewardFields({
  reward,
  locale,
  messages,
  onChange,
}: {
  reward: PreviewReward;
  locale: PreviewLocale;
  messages: PreviewMessages;
  onChange: (reward: PreviewReward) => void;
}) {
  switch (reward.kind) {
    case "line-percentage":
      return (
        <div className="grid gap-2 sm:grid-cols-2">
          <BpsField id={`${reward.id}-pct`} label={messages.percentage} bps={reward.percentageBps} messages={messages} onChange={(percentageBps) => onChange({ ...reward, percentageBps })} />
          <MinorField id={`${reward.id}-cap`} label={messages.cap} value={reward.capMinor} nullable messages={messages} onChange={(capMinor) => onChange({ ...reward, capMinor })} />
          <div className="sm:col-span-2">
            <TargetEditor target={reward.target} locale={locale} messages={messages} onChange={(target) => onChange({ ...reward, target })} />
          </div>
        </div>
      );
    case "line-fixed":
      return (
        <div className="grid gap-2 sm:grid-cols-2">
          <MinorField id={`${reward.id}-amount`} label={messages.amount} value={reward.amountMinor} messages={messages} onChange={(amountMinor) => onChange({ ...reward, amountMinor: amountMinor ?? 0 })} />
          <div className="sm:col-span-2">
            <TargetEditor target={reward.target} locale={locale} messages={messages} onChange={(target) => onChange({ ...reward, target })} />
          </div>
        </div>
      );
    case "line-target-price":
      return (
        <div className="grid gap-2 sm:grid-cols-2">
          <MinorField id={`${reward.id}-price`} label={messages.targetPrice} value={reward.priceMinor} messages={messages} onChange={(priceMinor) => onChange({ ...reward, priceMinor: priceMinor ?? 0 })} />
          <div className="sm:col-span-2">
            <TargetEditor target={reward.target} locale={locale} messages={messages} onChange={(target) => onChange({ ...reward, target })} />
          </div>
        </div>
      );
    case "cart-fixed":
      return (
        <div className="grid gap-2 sm:grid-cols-2">
          <MinorField id={`${reward.id}-amount`} label={messages.amount} value={reward.amountMinor} messages={messages} onChange={(amountMinor) => onChange({ ...reward, amountMinor: amountMinor ?? 0 })} />
          <MinorField id={`${reward.id}-min`} label={messages.minSubtotal} value={reward.minSubtotalMinor} nullable messages={messages} onChange={(minSubtotalMinor) => onChange({ ...reward, minSubtotalMinor })} />
        </div>
      );
    case "cart-percentage":
      return (
        <div className="grid gap-2 sm:grid-cols-3">
          <BpsField id={`${reward.id}-pct`} label={messages.percentage} bps={reward.percentageBps} messages={messages} onChange={(percentageBps) => onChange({ ...reward, percentageBps })} />
          <MinorField id={`${reward.id}-cap`} label={messages.cap} value={reward.capMinor} nullable messages={messages} onChange={(capMinor) => onChange({ ...reward, capMinor })} />
          <MinorField id={`${reward.id}-min`} label={messages.minSubtotal} value={reward.minSubtotalMinor} nullable messages={messages} onChange={(minSubtotalMinor) => onChange({ ...reward, minSubtotalMinor })} />
        </div>
      );
    case "quantity-tier":
      return (
        <div className="grid gap-2">
          <p className="text-[11px] font-bold text-muted">
            {messages.tiersCount.replace("{count}", String(reward.tiers.length))} · {messages.editTiers}
          </p>
          <TargetEditor target={reward.target} locale={locale} messages={messages} onChange={(target) => onChange({ ...reward, target })} />
        </div>
      );
    case "spend-tier":
      return (
        <p className="text-[11px] font-bold text-muted">
          {messages.tiersCount.replace("{count}", String(reward.tiers.length))} · {messages.editTiers}
        </p>
      );
    case "nth-item":
      return (
        <div className="grid gap-2 sm:grid-cols-3">
          <CountField id={`${reward.id}-n`} label={messages.nthN} value={reward.n} messages={messages} onChange={(n) => onChange({ ...reward, n })} />
          <Field id={`${reward.id}-selector`} label={messages.selector}>
            <Select value={reward.selector} onChange={(event) => onChange({ ...reward, selector: event.target.value as "cheapest" | "most-expensive" })}>
              <option value="cheapest">{messages.selectorCheapest}</option>
              <option value="most-expensive">{messages.selectorMostExpensive}</option>
            </Select>
          </Field>
          <BpsField id={`${reward.id}-pct`} label={messages.percentage} bps={reward.percentageBps} messages={messages} onChange={(percentageBps) => onChange({ ...reward, percentageBps })} />
          <div className="sm:col-span-3">
            <TargetEditor target={reward.target} locale={locale} messages={messages} onChange={(target) => onChange({ ...reward, target })} />
          </div>
        </div>
      );
    case "gift-line":
      return (
        <div className="grid gap-2 sm:grid-cols-2">
          <CountField id={`${reward.id}-trigger`} label={messages.triggerQty} value={reward.triggerQty} messages={messages} onChange={(triggerQty) => onChange({ ...reward, triggerQty })} />
          <CountField id={`${reward.id}-gift-qty`} label={messages.giftQty} value={reward.giftQty} messages={messages} onChange={(giftQty) => onChange({ ...reward, giftQty })} />
          <Field id={`${reward.id}-gift-variant`} label={messages.giftVariant}>
            <Select value={reward.giftVariantId} onChange={(event) => onChange({ ...reward, giftVariantId: event.target.value })}>
              {(previewFieldOptions("variantId") ?? []).map((option) => (
                <option key={option.id} value={option.id}>
                  {previewOptionLabel(option.labels, locale)}
                </option>
              ))}
            </Select>
          </Field>
          <Field id={`${reward.id}-inventory`} label={messages.inventoryPolicy}>
            <Select value={reward.inventoryPolicy} onChange={(event) => onChange({ ...reward, inventoryPolicy: event.target.value as "reserve" | "skip-if-unavailable" })}>
              <option value="reserve">{messages.inventoryReserve}</option>
              <option value="skip-if-unavailable">{messages.inventorySkip}</option>
            </Select>
          </Field>
          <MinorField id={`${reward.id}-gift-price`} label={messages.amount} value={reward.giftUnitPriceMinor} messages={messages} onChange={(value) => onChange({ ...reward, giftUnitPriceMinor: value ?? 0 })} />
          <div className="sm:col-span-2">
            <TargetEditor target={reward.target} locale={locale} messages={messages} onChange={(target) => onChange({ ...reward, target })} />
          </div>
        </div>
      );
    case "bundle-price":
      return (
        <div className="grid gap-2 sm:grid-cols-2">
          <MinorField id={`${reward.id}-bundle-price`} label={messages.bundlePrice} value={reward.priceMinor} messages={messages} onChange={(priceMinor) => onChange({ ...reward, priceMinor: priceMinor ?? 0 })} />
          <Field id={`${reward.id}-completeness`} label={messages.bundleCompleteness}>
            <Select value={reward.completeness} onChange={(event) => onChange({ ...reward, completeness: event.target.value as "all-of" | "choose-n" })}>
              <option value="all-of">{messages.bundleAllOf}</option>
              <option value="choose-n">{messages.bundleChooseN}</option>
            </Select>
          </Field>
          {reward.completeness === "choose-n" ? (
            <CountField id={`${reward.id}-choose`} label={messages.bundleChooseCount} value={reward.chooseCount ?? 1} messages={messages} onChange={(chooseCount) => onChange({ ...reward, chooseCount })} />
          ) : null}
          <div className="sm:col-span-2">
            <p className="mb-1 text-[11px] font-bold text-muted">{messages.bundleOffers}</p>
            <div className="max-h-40 space-y-1 overflow-y-auto rounded-lg border border-border p-1.5">
              {PREVIEW_OFFERS.map((offer) => (
                <Checkbox
                  key={offer.id}
                  label={previewOptionLabel(offer.labels, locale)}
                  checked={reward.bundleOfferIds.includes(offer.id)}
                  onChange={() =>
                    onChange({
                      ...reward,
                      bundleOfferIds: reward.bundleOfferIds.includes(offer.id)
                        ? reward.bundleOfferIds.filter((id) => id !== offer.id)
                        : [...reward.bundleOfferIds, offer.id],
                    })
                  }
                />
              ))}
            </div>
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
          {reward.mode === "percentage" ? (
            <BpsField id={`${reward.id}-pct`} label={messages.percentage} bps={reward.percentageBps ?? 0} messages={messages} onChange={(percentageBps) => onChange({ ...reward, percentageBps })} />
          ) : null}
          {reward.mode === "fixed" ? (
            <MinorField id={`${reward.id}-amount`} label={messages.amount} value={reward.amountMinor} messages={messages} onChange={(amountMinor) => onChange({ ...reward, amountMinor })} />
          ) : null}
          <div className="sm:col-span-3">
            <p className="mb-1 text-[11px] font-bold text-muted">{messages.targetMethods}</p>
            <div className="flex flex-wrap gap-2">
              {(previewFieldOptions("shippingMethod") ?? []).map((option) => (
                <Checkbox
                  key={option.id}
                  label={previewOptionLabel(option.labels, locale)}
                  checked={reward.targetMethods.includes(option.id)}
                  onChange={() =>
                    onChange({
                      ...reward,
                      targetMethods: reward.targetMethods.includes(option.id)
                        ? reward.targetMethods.filter((id) => id !== option.id)
                        : [...reward.targetMethods, option.id],
                    })
                  }
                />
              ))}
            </div>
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
          {reward.mode === "amount" ? (
            <MinorField id={`${reward.id}-amount`} label={messages.amount} value={reward.amountMinor} messages={messages} onChange={(amountMinor) => onChange({ ...reward, amountMinor })} />
          ) : (
            <BpsField id={`${reward.id}-pct`} label={messages.percentage} bps={reward.percentageBps ?? 0} messages={messages} onChange={(percentageBps) => onChange({ ...reward, percentageBps })} />
          )}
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
              <Input
                type="number"
                inputMode="decimal"
                min={1}
                step={0.5}
                dir="ltr"
                value={String(reward.multiplier)}
                onChange={(event) => {
                  const parsed = Number(event.target.value);
                  onChange({ ...reward, multiplier: Number.isFinite(parsed) && parsed > 0 ? parsed : 1 });
                }}
              />
            </Field>
          ) : (
            <CountField id={`${reward.id}-points`} label={messages.pointsFixed} value={reward.fixedPoints} messages={messages} onChange={(fixedPoints) => onChange({ ...reward, fixedPoints })} />
          )}
        </div>
      );
    case "referral":
      return (
        <div className="grid gap-2 sm:grid-cols-2">
          <MinorField id={`${reward.id}-referrer`} label={messages.referrerAmount} value={reward.referrerAmountMinor} messages={messages} onChange={(referrerAmountMinor) => onChange({ ...reward, referrerAmountMinor: referrerAmountMinor ?? 0 })} />
          <MinorField id={`${reward.id}-referee`} label={messages.refereeAmount} value={reward.refereeAmountMinor} messages={messages} onChange={(refereeAmountMinor) => onChange({ ...reward, refereeAmountMinor: refereeAmountMinor ?? 0 })} />
        </div>
      );
  }
}

export function PreviewRewardEditor({
  campaign,
  locale,
  messages,
  onChange,
}: {
  campaign: PreviewCampaign;
  locale: PreviewLocale;
  messages: PreviewMessages;
  onChange: (rewards: PreviewReward[]) => void;
}) {
  const [newKind, setNewKind] = useState<PreviewRewardKind>("line-percentage");
  const [expandedId, setExpandedId] = useState<string | null>(null);

  const replace = (reward: PreviewReward) =>
    onChange(campaign.rewards.map((item) => (item.id === reward.id ? reward : item)));

  const nextId = (): string => {
    let index = campaign.rewards.length + 1;
    while (campaign.rewards.some((reward) => reward.id === `r-${index}`)) index += 1;
    return `r-${index}`;
  };

  return (
    <section className="space-y-3" data-testid="promotion-preview-rewards">
      <div className="flex flex-wrap items-end justify-between gap-2">
        <div>
          <h2 className="text-lg font-black text-foreground">{messages.rewardsTitle}</h2>
          <p className="mt-1 max-w-2xl text-xs text-muted">{messages.rewardsSubtitle}</p>
        </div>
        <Badge tone={campaign.rewards.length > 0 ? "info" : "warning"}>
          {messages.rewardCount.replace("{count}", String(campaign.rewards.length))}
        </Badge>
      </div>

      {campaign.rewards.length === 0 ? (
        <Card className="!p-3">
          <p className="text-xs text-muted">{messages.noRewards}</p>
        </Card>
      ) : null}

      <div className="space-y-2">
        {campaign.rewards.map((reward, index) => (
          <Card key={reward.id} className="!p-3" data-testid={`promotion-preview-reward-${reward.id}`}>
            <div className="flex flex-wrap items-start justify-between gap-2">
              <div className="min-w-0">
                <div className="flex flex-wrap items-center gap-1">
                  <span className="inline-flex h-5 w-5 items-center justify-center rounded-full bg-primary text-[11px] font-black text-primary-foreground">
                    {index + 1}
                  </span>
                  <h3 className="text-sm font-black text-foreground">{previewRewardKindLabel(reward.kind, locale)}</h3>
                  <Badge tone={previewRewardAffectsPayable(reward.kind) ? "success" : "neutral"}>
                    {previewRewardAffectsPayable(reward.kind) ? messages.rewardPayable : messages.rewardPostOrder}
                  </Badge>
                </div>
                <p className="mt-1 text-xs text-muted">{messages.fundingSplit}: {formatPreviewFundingSplit(reward.funding, locale)}</p>
              </div>
              <div className="flex flex-wrap items-center gap-1">
                <Button type="button" tone="ghost" className="px-2 text-xs" aria-expanded={expandedId === reward.id} onClick={() => setExpandedId(current => current === reward.id ? null : reward.id)} data-testid={`promotion-preview-reward-toggle-${reward.id}`}>
                  {expandedId === reward.id ? (locale === "fa" ? "بستن جزئیات" : "Close details") : messages.edit}
                </Button>
                <Button
                  type="button"
                  tone="ghost"
                  className="px-2 text-[11px]"
                  onClick={() => { const id = nextId(); onChange([...campaign.rewards, { ...previewCloneReward(reward), id }]); setExpandedId(id); }}
                >
                  {messages.duplicateReward}
                </Button>
                <Button
                  type="button"
                  tone="ghost"
                  className="px-2 text-[11px] text-danger"
                  onClick={() => onChange(campaign.rewards.filter((item) => item.id !== reward.id))}
                >
                  {messages.removeReward}
                </Button>
              </div>
            </div>

            {expandedId === reward.id ? (
              <div className="mt-2 space-y-2 border-t border-border pt-2">
                <Field id={`reward-kind-${reward.id}`} label={messages.rewardKind}>
                <Select
                  aria-label={`${messages.rewardKind}: ${reward.id}`}
                  className="w-40"
                  value={reward.kind}
                  onChange={(event) => {
                    const next = previewNewReward(event.target.value as PreviewRewardKind, reward.id);
                    replace({ ...next, funding: reward.funding });
                  }}
                >
                  {PREVIEW_REWARD_KINDS.map((kind) => (
                    <option key={kind} value={kind}>
                      {previewRewardKindLabel(kind, locale)}
                    </option>
                  ))}
                </Select>
                </Field>
                <RewardFields reward={reward} locale={locale} messages={messages} onChange={replace} />
                <p className="text-xs text-muted">{locale === "fa" ? "ویرایش سهم تأمین فقط در زبانه تأمین و سقف‌ها انجام می‌شود." : "Edit funding shares only in the funding and limits tab."}</p>
              </div>
            ) : null}
          </Card>
        ))}
      </div>

      <div className="flex flex-wrap items-end gap-2 rounded-lg border border-dashed border-border p-2">
        <Field id="new-reward-kind" label={messages.rewardKind}>
          <Select value={newKind} onChange={(event) => setNewKind(event.target.value as PreviewRewardKind)} className="w-56">
            {PREVIEW_REWARD_KINDS.map((kind) => (
              <option key={kind} value={kind}>
                {previewRewardKindLabel(kind, locale)}
              </option>
            ))}
          </Select>
        </Field>
        <Button type="button" onClick={() => { const id = nextId(); onChange([...campaign.rewards, previewNewReward(newKind, id)]); setExpandedId(id); }} data-testid="promotion-preview-add-reward">
          {messages.addReward}
        </Button>
        <span className="pb-2 text-[11px] text-muted">{messages.nothingSaved}</span>
      </div>

      <p className="text-[11px] text-muted">
        {messages.fundingHint} {messages.sampleBadge}.
      </p>
    </section>
  );
}
