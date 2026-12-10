"use client";

/**
 * TOOBA-PROMOTION-P0 — نمایش فقط‌خواندنی کامل یک کمپین (پیش‌نمایش طراحی).
 *
 * هیچ ورودی قابل ویرایش یا action جهش‌دهنده‌ای ندارد؛ همان اطلاعات زبانه‌های هفت‌گانه را
 * به‌صورت خلاصه نشان می‌دهد تا «مشاهده» با ویرایش قاطی نشود.
 */

import { useRegistryLocale } from "../../../../lib/i18n/locale-context.tsx";
import { Badge, Card, formatJalaliDateTime } from "../../../../design-system";
import {
  PREVIEW_STORE_CURRENCY,
  previewCampaignRules,
  previewEmptyCustomerTarget,
  previewLocaleLanguageId,
  previewTextFor,
  previewRegistryCampaignName,
  previewTreeStats,
  type PreviewConditionNode,
  type PreviewCampaign,
  type PreviewLineSelector,
  type PreviewLocale,
} from "./preview-model.ts";
import { describeCondition } from "./preview-condition-summary.ts";
import { PREVIEW_BRANDS, PREVIEW_CATEGORIES, PREVIEW_OFFERS, PREVIEW_SELLERS } from "./preview-fixtures.ts";
import { formatPreviewFundingSplit, formatPreviewMoney, previewOptionLabel, previewRewardKindLabel, previewStatusLabel, previewStatusTone, type PreviewMessages } from "./preview-i18n.ts";

function selectorLabels(target: PreviewLineSelector, locale: PreviewLocale): string {
  if (target.kind === "all") return "";
  if (target.kind === "condition") return "";
  const source = target.kind === "offer" ? PREVIEW_OFFERS : target.kind === "category" ? PREVIEW_CATEGORIES : target.kind === "brand" ? PREVIEW_BRANDS : PREVIEW_SELLERS;
  return target.ids
    .map((id) => {
      const entry = source.find((row) => row.id === id);
      return entry ? previewOptionLabel(entry.labels, locale) : "";
    })
    .filter(Boolean)
    .join("، ");
}

function sellerLabels(campaign: PreviewCampaign, locale: PreviewLocale): string {
  const ids = campaign.ownerSellerId ? [campaign.ownerSellerId] : [];
  const labels = ids
    .map((id) => {
      const entry = PREVIEW_SELLERS.find((row) => row.id === id);
      return entry ? previewOptionLabel(entry.labels, locale) : "";
    })
    .filter(Boolean);
  return labels.join("، ");
}

function ReadOnlyCondition({node,locale,messages}:{node:PreviewConditionNode;locale:PreviewLocale;messages:PreviewMessages}){
  if(node.kind==="predicate"){
    const label=describeCondition(node,locale,messages);
    return <p className="break-words text-xs text-foreground">{label}</p>;
  }
  return <div className="min-w-0 space-y-1 border-s-2 border-border ps-2">
    <span className="text-xs font-semibold">{node.operator==="all"?messages.opAll:node.operator==="any"?messages.opAny:messages.opNot}</span>
    {node.children.map(child=><ReadOnlyCondition key={child.id} node={child} locale={locale} messages={messages}/>)}
  </div>;
}

export function PreviewReadOnly({ campaign, locale, messages }: { campaign: PreviewCampaign; locale: PreviewLocale; messages: PreviewMessages }) {
  const lang = previewLocaleLanguageId(locale);
  const registry = useRegistryLocale();
  const rules = previewCampaignRules(campaign);
  const scopes = [campaign.qualifyingScope, campaign.benefitScope].filter(Boolean);
  return (
    <section className="space-y-3" data-testid="promotion-preview-readonly">
      <p role="note" className="rounded-ds border border-border bg-secondary/50 px-3 py-2 text-xs text-muted">{messages.readOnlyNote}</p>
      <Card className="!p-3">
        <div className="flex flex-wrap items-center gap-2">
          <h3 className="text-base font-black text-foreground">{previewRegistryCampaignName(campaign.names, registry.locale, registry.languages) || messages.dash}</h3>
          <Badge tone={previewStatusTone(campaign.status)}>{previewStatusLabel(campaign.status, locale)}</Badge>
          <Badge tone="neutral">{messages.readOnlyBadge}</Badge>
          <span className="text-[11px] text-muted">v{campaign.version}</span>
        </div>
        <div className="mt-2 grid gap-2 text-xs sm:grid-cols-3">
          <p><span className="text-muted">{messages.currencyLabel}: </span>{(campaign.currencyCode ?? PREVIEW_STORE_CURRENCY) || messages.dash}</p>
          <p><span className="text-muted">{messages.startLabel}: </span>{formatJalaliDateTime(campaign.validFrom,locale)}</p>
          <p><span className="text-muted">{messages.endLabel}: </span>{formatJalaliDateTime(campaign.validTo,locale)}</p>
          <p><span className="text-muted">{messages.activationLabel}: </span>{campaign.claimPolicy === "code" ? campaign.couponCode ?? messages.activationCoupon : messages.activationAuto}</p>
          <p><span className="text-muted">{messages.ownerLabel}: </span>{sellerLabels(campaign, locale) || messages.listOwnerAll}</p>
          <p><span className="text-muted">{messages.rulesTitle}: </span>{rules.length}</p>
          {campaign.description ? <p className="sm:col-span-3"><span className="text-muted">{messages.descriptionLabel}: </span>{campaign.description}</p> : null}
        </div>
      </Card>

      <Card className="!p-3">
        <h3 className="text-sm font-black text-foreground">{messages.rulesTitle}</h3>
        <ul className="mt-2 space-y-2">
          {rules.map((rule, index) => (
            <li key={rule.id} className="rounded-lg border border-border p-2">
              <p className="text-xs font-bold text-foreground">{rule.names ? previewTextFor(rule.names, lang) : `${messages.ruleNameLabel} ${index + 1}`}</p>
              <p className="mt-0.5 text-[11px] text-muted">
                {previewTreeStats(rule.condition).predicateCount} {messages.condition}
                {" · "}
                {rule.rewards.length} {messages.rewards}
              </p>
              <div className="mt-2 rounded-ds border border-border p-2"><ReadOnlyCondition node={rule.condition} locale={locale} messages={messages}/></div>
              <ul className="mt-1 space-y-1">
                {rule.rewards.map((reward) => (
                  <li key={reward.id} className="flex flex-wrap items-center gap-1 text-[11px]">
                    <Badge tone="neutral">{previewRewardKindLabel(reward.kind, locale)}</Badge>
                    <span className="text-muted">{messages.funding}: {formatPreviewFundingSplit(reward.funding, locale)}</span>
                    {"target" in reward && selectorLabels(reward.target, locale) ? <span className="text-muted">{messages.rewardTarget}: {selectorLabels(reward.target, locale)}</span> : null}
                  </li>
                ))}
              </ul>
            </li>
          ))}
        </ul>
      </Card>

      <Card className="!p-3">
        <h3 className="text-sm font-black text-foreground">{messages.customerTargetTitle}</h3>
        {(() => {
          const target = campaign.targetCustomers ?? previewEmptyCustomerTarget();
          const count = (condition: typeof target.include): number => condition.rules.reduce((total, rule) => total + ("rules" in rule ? count(rule as typeof target.include) : 1), 0);
          return (
            <div className="mt-2 space-y-1 text-xs">
              <p>{target.mode === "all" ? messages.customerReadOnlyAll : messages.customerReadOnlySelected}</p>
              {target.mode === "selected" ? <p className="text-muted">{messages.customerTargetIncludeTitle}: {count(target.include)} · {messages.customerTargetExcludeTitle}: {count(target.exclude)}</p> : null}
              <p className="text-[11px] text-muted">{messages.customerTargetPrecedence}</p>
            </div>
          );
        })()}
      </Card>

      <Card className="!p-3">
        <h3 className="text-sm font-black text-foreground">{messages.fundingTitle}</h3>
        <div className="mt-2 grid gap-1 text-xs sm:grid-cols-2">
          <p>{messages.budgetAmount}: {campaign.limits.budgetMinor === null ? messages.noBudget : formatPreviewMoney(campaign.limits.budgetMinor, locale)}</p>
          <p>{messages.budgetConsumed}: {formatPreviewMoney(campaign.limits.consumedMinor, locale)}</p>
          <p>{messages.quotaTotal}: {campaign.limits.totalRedemptionsCap ?? messages.unlimited}</p>
          <p>{messages.quotaUsed}: {campaign.limits.usedTotal}</p>
          <p>{messages.minPriceFloor}: {campaign.limits.minPriceFloorMinor === null ? messages.noCap : formatPreviewMoney(campaign.limits.minPriceFloorMinor, locale)}</p>
          <p>{messages.stacking}: {campaign.stacking}</p>
          <p>{messages.priority}: {campaign.priority}</p>
          <p>{messages.claimPolicyLabel}: {campaign.claimPolicy === "code" ? messages.claimCode : messages.claimAuto}</p>
        </div>
        {scopes.length > 0 ? <p className="mt-2 text-[11px] text-muted">{messages.scopeSummaryFilter}: {scopes.map((scope) => (scope ? (scope.mode === "all" ? messages.scopeSummaryAll : scope.mode === "filter" ? messages.scopeSummaryFilter : messages.scopeSummaryDirect) : messages.scopeSummaryNone)).join(" · ")}</p> : null}
        <p className="mt-1 text-[11px] text-muted">{messages.reviewGate}</p>
        <p className="mt-1 text-[11px] text-muted">{messages.simHypotheticalNote}</p>
      </Card>
    </section>
  );
}
