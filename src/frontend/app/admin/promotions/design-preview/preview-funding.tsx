"use client";

/**
 * TOOBA-PROMOTION-P0 — تأمین مالی و محدودیت‌ها (پیش‌نمایش طراحی).
 *
 * - زبانهٔ «تأمین مالی»: بودجه/مصرف جدا، و تأمین مستقل هر سود. فقط حالت «مشترک» سه سهم را باز می‌کند.
 * - زبانهٔ «محدودیت‌ها»: سقف‌های مصرف، پشته‌سازی، اولویت و سیاست کد؛ جدا از دامنه و تأمین.
 * - تصمیم‌های تجاری باز فقط برچسب «نیازمند تصویب» دارند و هیچ سیاستی اختراع نمی‌شود.
 */

import { Badge, Card, Checkbox, Field, Input, Select } from "../../../../design-system";
import {
  PREVIEW_FUNDING_FULL_BPS,
  PREVIEW_STACKING_POLICIES,
  previewFundingIsValid,
  previewFundingMode,
  previewFundingPolicyGates,
  previewFundingTotalBps,
  previewLimitState,
  previewTierBenefits,
  type PreviewCampaign,
  type PreviewClaimPolicy,
  type PreviewFundingSplit,
  type PreviewLimits,
  type PreviewLocale,
  type PreviewReward,
  type PreviewStackingPolicy,
} from "./preview-model.ts";
import {
  formatPreviewFundingSplit,
  formatPreviewMoney,
  formatPreviewNumber,
  formatPreviewPercent,
  previewRewardKindLabel,
  previewStackingLabel,
  type PreviewMessages,
} from "./preview-i18n.ts";

export function PreviewFundingBars({ split, ariaLabel }: { split: PreviewFundingSplit; ariaLabel: string }) {
  const total = Math.max(1, previewFundingTotalBps(split));
  const segments: Array<{ key: string; bps: number; className: string }> = [
    { key: "platform", bps: split.platformBps, className: "bg-primary" },
    { key: "seller", bps: split.sellerBps, className: "bg-info" },
    { key: "partner", bps: split.partnerBps, className: "bg-warning" },
  ];
  return (
    <div role="img" aria-label={ariaLabel} className="flex h-2 w-full overflow-hidden rounded-full bg-secondary">
      {segments.map((segment) => (segment.bps > 0 ? <div key={segment.key} className={`h-full ${segment.className}`} style={{ width: `${(segment.bps / total) * 100}%` }} /> : null))}
    </div>
  );
}

export function PreviewFundingSplitEditor({
  split,
  index,
  locale,
  messages,
  onChange,
}: {
  split: PreviewFundingSplit;
  index: number;
  locale: PreviewLocale;
  messages: PreviewMessages;
  onChange: (split: PreviewFundingSplit) => void;
}) {
  const toBps = (text: string): number => {
    const parsed = Number(text.trim());
    if (!Number.isFinite(parsed) || parsed < 0) return 0;
    return Math.min(PREVIEW_FUNDING_FULL_BPS, Math.round(parsed * 100));
  };
  const valid = previewFundingIsValid(split);
  const rows: Array<{ key: "platformBps" | "sellerBps" | "partnerBps"; label: string }> = [
    { key: "platformBps", label: messages.platformShare },
    { key: "sellerBps", label: messages.sellerShare },
    { key: "partnerBps", label: messages.partnerShare },
  ];
  return (
    <div className="space-y-1" data-testid={`promotion-preview-funding-split-${index}`}>
      <div className="grid gap-1.5 sm:grid-cols-3">
        {rows.map((row) => (
          <Field key={row.key} id={`split-${index}-${row.key}`} label={row.label}>
            <Input type="number" inputMode="decimal" min={0} max={100} step={1} dir="ltr" value={String(split[row.key] / 100)} onChange={(event) => onChange({ ...split, [row.key]: toBps(event.target.value) })} />
          </Field>
        ))}
      </div>
      <div className="flex flex-wrap items-center gap-1.5">
        <PreviewFundingBars split={split} ariaLabel={formatPreviewFundingSplit(split, locale)} />
        <Badge tone={valid ? "success" : "danger"}>{messages.fundingTotal.replace("{total}", formatPreviewPercent(previewFundingTotalBps(split), locale))}</Badge>
        <span className="text-[11px] text-muted">{valid ? messages.fundingSumOk : messages.fundingInvalid}</span>
      </div>
    </div>
  );
}

function NumericField({ id, label, hint, value, step = 1, onChange }: { id: string; label: string; hint?: string; value: number | null; step?: number; onChange: (value: number | null) => void }) {
  return (
    <Field id={id} label={label} hint={hint}>
      <Input
        type="number"
        inputMode="numeric"
        min={0}
        step={step}
        dir="ltr"
        value={value === null ? "" : String(value)}
        placeholder="—"
        onChange={(event) => {
          const trimmed = event.target.value.trim();
          if (trimmed.length === 0) return onChange(null);
          const parsed = Number(trimmed);
          onChange(Number.isFinite(parsed) && parsed >= 0 ? parsed : null);
        }}
      />
    </Field>
  );
}

const MODE_OPTIONS: Array<{ mode: "seller" | "platform" | "partner" | "shared"; key: keyof PreviewMessages }> = [
  { mode: "seller", key: "fundingModeSeller" },
  { mode: "platform", key: "fundingModePlatform" },
  { mode: "partner", key: "fundingModePartner" },
  { mode: "shared", key: "fundingModeShared" },
];

function splitForMode(mode: "seller" | "platform" | "partner" | "shared", current: PreviewFundingSplit): PreviewFundingSplit {
  if (mode === "seller") return { platformBps: 0, sellerBps: PREVIEW_FUNDING_FULL_BPS, partnerBps: 0 };
  if (mode === "platform") return { platformBps: PREVIEW_FUNDING_FULL_BPS, sellerBps: 0, partnerBps: 0 };
  if (mode === "partner") return { platformBps: 0, sellerBps: 0, partnerBps: PREVIEW_FUNDING_FULL_BPS };
  return previewFundingIsValid(current) && previewFundingMode(current) === "shared" ? current : { platformBps: 6000, sellerBps: 4000, partnerBps: 0 };
}

function FundingEditor({
  label,
  split,
  index,
  locale,
  messages,
  onChange,
}: {
  label: string;
  split: PreviewFundingSplit;
  index: number;
  locale: PreviewLocale;
  messages: PreviewMessages;
  onChange: (split: PreviewFundingSplit) => void;
}) {
  const mode = previewFundingMode(split);
  const resolved = mode === "invalid" ? "shared" : mode;
  const shared = resolved === "shared";
  const gates = previewFundingPolicyGates(split);
  return (
    <div className="space-y-1.5 rounded-lg border border-border p-2">
      <div className="flex flex-wrap items-center justify-between gap-1">
        <p className="text-xs font-bold text-foreground">{label}</p>
        <Badge tone={shared ? "info" : "neutral"}>{messages[MODE_OPTIONS.find((option) => option.mode === resolved)?.key ?? "fundingModeShared"]}</Badge>
      </div>
      <Field id={`funding-mode-${index}`} label={messages.fundingModeLabel}>
        <Select value={resolved} onChange={(event) => onChange(splitForMode(event.target.value as "seller" | "platform" | "partner" | "shared", split))}>
          {MODE_OPTIONS.map((option) => (
            <option key={option.mode} value={option.mode}>
              {messages[option.key]}
            </option>
          ))}
        </Select>
      </Field>
      {shared ? (
        <>
          <PreviewFundingSplitEditor split={split} index={index} locale={locale} messages={messages} onChange={onChange} />
          <p className="text-[11px] text-muted">{messages.fundingSharedHint}</p>
        </>
      ) : (
        <div className="flex flex-wrap items-center gap-2">
          <PreviewFundingBars split={split} ariaLabel={formatPreviewFundingSplit(split, locale)} />
          <span className="text-[11px] text-muted">{messages.fundingSinglePayer} · {formatPreviewFundingSplit(split, locale)}</span>
        </div>
      )}
      {gates.length > 0 ? (
        <p role="alert" className="rounded-lg border border-warning/40 bg-warning/10 px-2 py-1 text-[11px] font-bold text-warning">
          {messages.fundingPartnerGate}
        </p>
      ) : null}
    </div>
  );
}

function TierBenefitFunding({
  reward,
  baseIndex,
  locale,
  messages,
  onChange,
}: {
  reward: Extract<PreviewReward, { kind: "quantity-tier" | "spend-tier" }>;
  baseIndex: number;
  locale: PreviewLocale;
  messages: PreviewMessages;
  onChange: (reward: PreviewReward) => void;
}) {
  const update = (tierIndex: number, benefitIndex: number, split: PreviewFundingSplit) => {
    const tiers = reward.tiers.map((tier, index) => {
      if (index !== tierIndex) return tier;
      const benefits = previewTierBenefits(tier).map((benefit, benefitIdx) => (benefitIdx === benefitIndex ? { ...benefit, funding: split } : benefit));
      return { ...tier, benefits, percentageBps: null, fixedAmountMinor: null };
    });
    onChange({ ...reward, tiers });
  };
  return (
    <div className="space-y-2">
      <p className="text-[11px] font-bold text-muted">{messages.tierBenefitFunding}</p>
      {reward.tiers.map((tier, tierIndex) => (
        <div key={tier.id} className="space-y-1">
          {previewTierBenefits(tier).map((benefit, benefitIndex) => (
            <FundingEditor
              key={`${tier.id}-${benefitIndex}`}
              label={`${messages.tiersTitle} ${tierIndex + 1} · ${previewRewardKindLabel(reward.kind, locale)}`}
              split={benefit.funding ?? reward.funding}
              index={baseIndex + tierIndex * 10 + benefitIndex}
              locale={locale}
              messages={messages}
              onChange={(split) => update(tierIndex, benefitIndex, split)}
            />
          ))}
        </div>
      ))}
    </div>
  );
}

export function PreviewFunding({
  campaign,
  locale,
  messages,
  onChangeLimits,
  section = "funding",
  onChangeStacking,
  onChangeRewards,
}: {
  campaign: PreviewCampaign;
  locale: PreviewLocale;
  messages: PreviewMessages;
  onChangeLimits: (limits: PreviewLimits) => void;
  section?: "funding" | "limits";
  onChangeRewards: (rewards: PreviewReward[]) => void;
  onChangeStacking: (patch: Partial<Pick<PreviewCampaign, "stacking" | "priority" | "exclusiveGroup" | "claimPolicy" | "couponCode">>) => void;
}) {
  const limits = campaign.limits;
  const state = previewLimitState(limits);
  const patch = (next: Partial<PreviewLimits>) => onChangeLimits({ ...limits, ...next });
  const replaceReward = (reward: PreviewReward) => onChangeRewards(campaign.rewards.map((item) => (item.id === reward.id ? reward : item)));

  const gatedItems: Array<keyof PreviewMessages> = ["gatedB2b", "gatedCoupon", "gatedManual", "gatedTax", "gatedReturns", "gatedPayment", "gatedShipping", "gatedWinner"];

  return (
    <section className="space-y-3" data-testid={section === "funding" ? "promotion-preview-funding" : "promotion-preview-limits"}>
      <div>
        <h2 className="text-lg font-black text-foreground">{section === "funding" ? messages.fundingTitle : messages.fundingTitle + " · " + messages.limitsPolicyTitle}</h2>
        <p className="mt-1 max-w-2xl text-xs text-muted">{messages.fundingSubtitle}</p>
      </div>

      {section === "funding" ? (
        <>
          <Card className="!p-3">
            <div className="flex flex-wrap items-center justify-between gap-2">
              <h3 className="text-sm font-black text-foreground">{messages.budget}</h3>
              <Badge tone={(state.budgetRatio ?? 0) >= 0.95 ? "danger" : (state.budgetRatio ?? 0) >= 0.8 ? "warning" : "success"}>
                {formatPreviewPercent(Math.round((state.budgetRatio ?? 0) * PREVIEW_FUNDING_FULL_BPS), locale)}
              </Badge>
            </div>
            <div className="mt-2 grid gap-2 sm:grid-cols-3">
              <NumericField id="limit-budget" label={messages.budgetAmount} value={limits.budgetMinor} onChange={(value) => patch({ budgetMinor: value })} />
              <div data-testid="limit-consumed">
                <p className="text-xs text-muted">{messages.budgetConsumed}</p>
                <p className="mt-2 tabular-nums text-sm">{formatPreviewMoney(limits.consumedMinor, locale)}</p>
              </div>
              <div className="text-[11px]">
                <p className="font-bold text-muted">{messages.budgetRemaining}</p>
                <p className="mt-2 tabular-nums text-foreground">{state.budgetRemainingMinor === null ? messages.noBudget : formatPreviewMoney(state.budgetRemainingMinor, locale)}</p>
              </div>
            </div>
            <div className="mt-2">
              <div className="h-2 w-full overflow-hidden rounded-full bg-secondary" role="img" aria-label={messages.budget}>
                <div className={(state.budgetRatio ?? 0) >= 0.95 ? "h-full bg-danger" : (state.budgetRatio ?? 0) >= 0.8 ? "h-full bg-warning" : "h-full bg-primary"} style={{ width: `${Math.round((state.budgetRatio ?? 0) * 100)}%` }} />
              </div>
              <p className="mt-1 text-[11px] text-muted">{messages.budgetUsage.replace("{used}", formatPreviewMoney(limits.consumedMinor, locale)).replace("{total}", limits.budgetMinor === null ? messages.unlimited : formatPreviewMoney(limits.budgetMinor, locale))}</p>
            </div>
            <p className="mt-2 text-[11px] text-muted">{messages.budgetNote}</p>
          </Card>

          <Card className="!p-3">
            <h3 className="text-sm font-black text-foreground">{messages.fundingPerReward}</h3>
            <p className="mt-1 text-[11px] text-muted">{messages.fundingPerBenefitNote}</p>
            <div className="mt-2 space-y-3">
              {campaign.rewards.length === 0 ? <p className="text-[11px] text-muted">{messages.noRewards}</p> : null}
              {campaign.rewards.map((reward, index) => (
                <div key={reward.id} className="space-y-1.5">
                  <FundingEditor label={`${index + 1}. ${previewRewardKindLabel(reward.kind, locale)}`} split={reward.funding} index={index} locale={locale} messages={messages} onChange={(split) => replaceReward({ ...reward, funding: split })} />
                  {reward.kind === "quantity-tier" || reward.kind === "spend-tier" ? (
                    <TierBenefitFunding reward={reward} baseIndex={1000 + index * 100} locale={locale} messages={messages} onChange={replaceReward} />
                  ) : null}
                </div>
              ))}
            </div>
            <p className="mt-2 text-[11px] text-muted">{messages.nothingSaved}</p>
          </Card>
        </>
      ) : (
        <>
          <div className="grid gap-3 lg:grid-cols-2">
            <Card className="!p-3">
              <h3 className="text-sm font-black text-foreground">{messages.limitsCapsTitle}</h3>
              <div className="mt-2 grid gap-2 sm:grid-cols-2">
                <NumericField id="limit-total" label={messages.quotaTotal} value={limits.totalRedemptionsCap} onChange={(value) => patch({ totalRedemptionsCap: value })} />
                <div data-testid="limit-used">
                  <p className="text-xs text-muted">{messages.quotaUsed}</p>
                  <p className="mt-2 tabular-nums text-sm">{formatPreviewNumber(limits.usedTotal, locale)}</p>
                </div>
                <NumericField id="limit-per-customer" label={messages.quotaPerCustomer} value={limits.perCustomerCap} onChange={(value) => patch({ perCustomerCap: value })} />
                <div data-testid="limit-customer-used">
                  <p className="text-xs text-muted">{messages.quotaCustomerUsed}</p>
                  <p className="mt-2 tabular-nums text-sm">{formatPreviewNumber(limits.usedByCustomer, locale)}</p>
                </div>
              </div>
              <div className="mt-2 grid gap-2 sm:grid-cols-2">
                <NumericField id="limit-floor" label={messages.minPriceFloor} value={limits.minPriceFloorMinor} onChange={(value) => patch({ minPriceFloorMinor: value })} />
                <div className="text-[11px]">
                  <p className="font-bold text-muted">{messages.budgetRemaining}</p>
                  <p className="mt-2 tabular-nums text-foreground">
                    {state.totalRemaining === null ? messages.unlimited : `${formatPreviewNumber(state.totalRemaining, locale)} / ${formatPreviewNumber(limits.totalRedemptionsCap ?? 0, locale)}`}
                  </p>
                </div>
              </div>
              <p className="mt-2 text-[11px] text-muted">{messages.limitsHint}</p>
            </Card>

            <Card className="!p-3">
              <h3 className="text-sm font-black text-foreground">{messages.stackingTitle}</h3>
              <div className="mt-2 grid gap-2 sm:grid-cols-2">
                <Field id="stacking-policy" label={messages.stacking} hint={messages.stackingHint}>
                  <Select value={campaign.stacking} onChange={(event) => onChangeStacking({ stacking: event.target.value as PreviewStackingPolicy })}>
                    {PREVIEW_STACKING_POLICIES.map((policy) => (
                      <option key={policy} value={policy}>
                        {previewStackingLabel(policy, locale)}
                      </option>
                    ))}
                  </Select>
                </Field>
                <NumericField id="stacking-priority" label={messages.priority} hint={messages.priorityHint} value={campaign.priority} onChange={(value) => onChangeStacking({ priority: value ?? 0 })} />
                <Field id="stacking-group" label={messages.exclusiveGroupLabel}>
                  <Input value={campaign.exclusiveGroup ?? ""} placeholder={messages.exclusiveGroupPlaceholder} onChange={(event) => onChangeStacking({ exclusiveGroup: event.target.value.trim() || null })} />
                </Field>
                <Field id="claim-policy" label={messages.claimPolicyLabel}>
                  <Select value={campaign.claimPolicy} onChange={(event) => onChangeStacking({ claimPolicy: event.target.value as PreviewClaimPolicy })}>
                    <option value="auto">{messages.claimAuto}</option>
                    <option value="code">{messages.claimCode}</option>
                  </Select>
                </Field>
                <Field id="coupon-binding" label={messages.couponBinding}>
                  <Input value={campaign.couponCode ?? ""} placeholder={messages.couponBindingPlaceholder} dir="ltr" onChange={(event) => onChangeStacking({ couponCode: event.target.value.trim().toUpperCase() || null })} />
                </Field>
                <div className="text-[11px]">
                  <p className="font-bold text-muted">{messages.status}</p>
                  <p className="mt-2 text-foreground">{messages.limitsSavedNote}</p>
                </div>
              </div>
              <div className="mt-2 rounded-ds border border-border p-2" data-testid="promotion-preview-scope-protection"><Checkbox label={locale === "fa" ? "جلوگیری از اعمال تخفیف‌های دیگر (نیازمند تعیین سیاست)" : "Exclude other discounts (policy approval required)"} checked={campaign.scope?.protectedFromOtherDiscounts ?? false} disabled onChange={() => undefined} /><p className="text-[11px] text-muted">{messages.gatedBadge}</p></div>
              <p className="mt-2 text-[11px] text-muted">{messages.stackingSeparateNote}</p>
            </Card>
          </div>

          <Card className="!p-3">
            <div className="flex flex-wrap items-center justify-between gap-2">
              <div>
                <h3 className="text-sm font-black text-foreground">{messages.gatedTitle}</h3>
                <p className="mt-1 text-[11px] text-muted">{messages.gatedSubtitle}</p>
              </div>
              <Badge tone="warning">{messages.gatedBadge}</Badge>
            </div>
            <div className="mt-2 grid gap-1.5 sm:grid-cols-2">
              {gatedItems.map((key) => (
                <div key={key} className="flex items-center justify-between gap-2 rounded-lg border border-dashed border-border bg-secondary/30 px-2 py-1.5">
                  <Checkbox label={messages[key]} checked={false} disabled onChange={() => undefined} />
                  <Badge tone="warning">{messages.gatedBadge}</Badge>
                </div>
              ))}
            </div>
          </Card>
        </>
      )}
    </section>
  );
}
