"use client";

/**
 * TOOBA-PROMOTION-P0 — نمایش فقط‌خواندنی کامل یک کمپین (پیش‌نمایش طراحی).
 *
 * هیچ ورودی قابل ویرایش یا action جهش‌دهنده‌ای ندارد؛ همان اطلاعات زبانه‌های هفت‌گانه را
 * به‌صورت خلاصه نشان می‌دهد تا «مشاهده» با ویرایش قاطی نشود.
 */

import { useApprovedCatalog } from "./catalog-context.tsx";
import { catalogReferenceNumber } from "../components/catalog-reference-display.ts";
import type { ApprovedCatalogSnapshot } from "./catalog-snapshot.ts";
import { useRegistryLocale } from "../../../lib/i18n/locale-context.tsx";
import { legacyResourceLocaleForCulture } from "../../../lib/i18n/locale.ts";
import { Badge, Card, formatJalaliDateTime } from "../../../design-system";
import {
  PREVIEW_STORE_CURRENCY,
  previewEmptyCustomerTarget,
  previewRegistryCampaignName,
  previewTreeStats,
  type PreviewConditionNode,
  type PreviewCampaign,
  type PreviewLineSelector,
  type PreviewLocale,
} from "./preview-model.ts";
import { describeCondition } from "./preview-condition-summary.ts";
import { formatPreviewFundingSplit, formatPreviewMoney, previewOptionLabel, previewRewardKindLabel, previewStatusLabel, previewStatusTone, type PreviewMessages } from "./preview-i18n.ts";

function selectorLabels(target: PreviewLineSelector, locale: PreviewLocale, catalog: ApprovedCatalogSnapshot): string {
  const { PREVIEW_OFFERS, PREVIEW_CATEGORIES, PREVIEW_BRANDS, PREVIEW_SELLERS } = catalog;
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

function sellerLabels(campaign: PreviewCampaign, locale: PreviewLocale, catalog: ApprovedCatalogSnapshot): string {
  const { PREVIEW_SELLERS } = catalog;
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
  const catalog = useApprovedCatalog();
  if(node.kind==="predicate"){
    const label=describeCondition(node,locale,messages,catalog);
    return <p className="break-words text-xs text-foreground">{label}</p>;
  }
  return <div className="min-w-0 space-y-1 border-s-2 border-border ps-2">
    <span className="text-xs font-semibold">{node.operator==="all"?messages.opAll:node.operator==="any"?messages.opAny:messages.opNot}</span>
    {node.children.map(child=><ReadOnlyCondition key={child.id} node={child} locale={locale} messages={messages}/>)}
  </div>;
}

export function PreviewReadOnly({ campaign, locale, messages }: { campaign: PreviewCampaign; locale: PreviewLocale; messages: PreviewMessages }) {
  const catalog = useApprovedCatalog();
  const registry = useRegistryLocale();
  const scopes = [campaign.qualifyingScope, campaign.benefitScope].filter(Boolean);
  const currency = campaign.currencyCode ?? (catalog.operational ? "" : PREVIEW_STORE_CURRENCY);
  const money = (value: number) => catalog.operational
    ? currency ? `${catalogReferenceNumber(value, registry.locale.culture, messages.dash)} ${currency}` : messages.dash
    : formatPreviewMoney(value, locale, currency);
  return (
    <section className="space-y-3" data-testid="promotion-preview-readonly">
      <p role="note" className="rounded-ds border border-border bg-secondary/50 px-3 py-2 text-xs text-muted">{messages.readOnlyNote}</p>
      <Card className="!p-3">
        <div className="flex flex-wrap items-center gap-2">
          <h3 className="text-base font-black text-foreground">{previewRegistryCampaignName(campaign.names, registry.locale, registry.languages) || campaign.contractName || messages.dash}</h3>
          <Badge tone={previewStatusTone(campaign.status)}>{previewStatusLabel(campaign.status, locale)}</Badge>
          <Badge tone="neutral">{messages.readOnlyBadge}</Badge>
          <span className="text-[11px] text-muted">v{campaign.version}</span>
        </div>
        <div className="mt-2 grid gap-2 text-xs sm:grid-cols-3">
          <p><span className="text-muted">{messages.currencyLabel}: </span>{currency || messages.dash}</p>
          <p><span className="text-muted">{messages.startLabel}: </span>{formatJalaliDateTime(campaign.validFrom,legacyResourceLocaleForCulture(locale))}</p>
          <p><span className="text-muted">{messages.endLabel}: </span>{formatJalaliDateTime(campaign.validTo,legacyResourceLocaleForCulture(locale))}</p>
          <p><span className="text-muted">{messages.activationLabel}: </span>{campaign.claimPolicy === "code" ? campaign.couponCode ?? messages.activationCoupon : messages.activationAuto}</p>
          <p><span className="text-muted">{messages.ownerLabel}: </span>{sellerLabels(campaign, locale, catalog) || messages.listOwnerAll}</p>
          <p><span className="text-muted">{messages.rewards}: </span>{campaign.rewards.length}</p>
          {campaign.description ? <p className="sm:col-span-3"><span className="text-muted">{messages.descriptionLabel}: </span>{campaign.description}</p> : null}
        </div>
      </Card>

      <Card className="!p-3">
        <h3 className="text-sm font-black text-foreground">{messages.navConditions}</h3>
        <p className="mt-0.5 text-[11px] text-muted">{previewTreeStats(campaign.condition).predicateCount} {messages.condition}</p>
        <div className="mt-2 rounded-ds border border-border p-2"><ReadOnlyCondition node={campaign.condition} locale={locale} messages={messages}/></div>
      </Card>

      <Card className="!p-3">
        <h3 className="text-sm font-black text-foreground">{messages.navRewards}</h3>
        <ul className="mt-2 space-y-1">
          {campaign.rewards.map((reward) => (
            <li key={reward.id} className="flex flex-wrap items-center gap-1 text-[11px]">
              <Badge tone="neutral">{previewRewardKindLabel(reward.kind, locale)}</Badge>
              <span className="text-muted">{messages.funding}: {formatPreviewFundingSplit(reward.funding, locale)}</span>
              {"target" in reward && selectorLabels(reward.target, locale, catalog) ? <span className="text-muted">{messages.rewardTarget}: {selectorLabels(reward.target, locale, catalog)}</span> : null}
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
          <p>{messages.budgetAmount}: {campaign.limits.budgetMinor === null ? messages.noBudget : money(campaign.limits.budgetMinor)}</p>
          <p>{messages.budgetConsumed}: {catalog.operational ? messages.dash : money(campaign.limits.consumedMinor)}</p>
          <p>{messages.quotaTotal}: {campaign.limits.totalRedemptionsCap ?? messages.unlimited}</p>
          <p>{messages.quotaUsed}: {catalog.operational ? messages.dash : campaign.limits.usedTotal}</p>
          <p>{messages.minPriceFloor}: {campaign.limits.minPriceFloorMinor === null ? messages.noCap : money(campaign.limits.minPriceFloorMinor)}</p>
          <p>{messages.stacking}: {campaign.stacking}</p>
          <p>{messages.priority}: {campaign.priority}</p>
          <p>{messages.claimPolicyLabel}: {campaign.claimPolicy === "code" ? messages.claimCode : messages.claimAuto}</p>
        </div>
        {scopes.length > 0 ? <p className="mt-2 text-[11px] text-muted">{messages.scopeSummaryFilter}: {scopes.map((scope) => (scope ? (scope.mode === "all" ? messages.scopeSummaryAll : scope.mode === "filter" ? messages.scopeSummaryFilter : messages.scopeSummaryDirect) : messages.scopeSummaryNone)).join(" · ")}</p> : null}
        <p className="mt-1 text-[11px] text-muted">{messages.reviewGate}</p>
        {!catalog.operational ? <p className="mt-1 text-[11px] text-muted">{messages.simHypotheticalNote}</p> : null}
      </Card>
    </section>
  );
}
