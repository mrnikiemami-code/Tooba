"use client";

import { useEffect, useState, type ReactNode } from "react";
import { Button } from "../../../design-system";
import { loadSellerParticipationScopePage } from "../seller-participation-api";

import type { RegistryLocaleDefinition } from "../../../lib/i18n/registry-locale-model";
import {
  formatSellerParticipationDate,
  formatSellerParticipationMinor as minor,
  type SellerParticipationMessages,
} from "../../../lib/i18n/seller-participation-messages";
import type {
  SellerParticipationBenefit,
  SellerParticipationBenefitCap,
  SellerParticipationConditionNode,
  SellerParticipationConditionSummary,
  SellerParticipationGiftRow,
  SellerParticipationLimits,
  SellerParticipationScopeGroup,
  SellerParticipationScopeReference,
  SellerParticipationScopePage,
  SellerParticipationTerms,
  SellerParticipationTier,
  SellerParticipationTierCap,
} from "../seller-participation-api";

type Props = {
  terms: SellerParticipationTerms;
  sellerPartyId?: string;
  requestId?: string;
  locale: Pick<RegistryLocaleDefinition, "culture" | "calendar">;
  m: SellerParticipationMessages;
  giftReplacement?: ReactNode;
};

function bps(value: number | null | undefined, culture: string): string {
  if (value == null) return "—";
  return `${new Intl.NumberFormat(culture, { maximumFractionDigits: 2 }).format(value / 100)}٪`;
}

function qty(value: number | null | undefined, culture: string): string {
  if (value == null) return "—";
  return new Intl.NumberFormat(culture, { maximumFractionDigits: 6 }).format(value);
}

function exactQuantity(value: number | null, echo: string | null, culture: string): string {
  if (echo !== null) return echo;
  return qty(value, culture);
}

function familyLabel(family: string, m: SellerParticipationMessages): string {
  switch (family) {
    case "percentage_off": return m.termsFamilyPercentageOff;
    case "fixed_amount_off": return m.termsFamilyFixedAmountOff;
    case "set_price": return m.termsFamilySetPrice;
    case "gift_product": return m.termsFamilyGiftProduct;
    case "gift_bundle": return m.termsFamilyGiftBundle;
    case "gift_choice": return m.termsFamilyGiftChoice;
    case "shipping_discount": return m.termsFamilyShippingDiscount;
    case "cashback": return m.termsFamilyCashback;
    case "loyalty_points": return m.termsFamilyLoyaltyPoints;
    default: return family;
  }
}

function benefitLabel(family: string, ordinal: number, culture: string, m: SellerParticipationMessages): string {
  return `#${ordinal.toLocaleString(culture)} ${familyLabel(family, m)}`;
}

function planScopeLabel(scope: string, m: SellerParticipationMessages): string {
  return scope === "benefit_override" ? m.termsPlanOverride : m.termsPlanDefault;
}

function planModeLabel(mode: string, m: SellerParticipationMessages): string {
  switch (mode) {
    case "platform": return m.termsPlanModePlatform;
    case "seller": return m.termsPlanModeSeller;
    case "partner": return m.termsPlanModePartner;
    case "shared": return m.termsPlanModeShared;
    default: return mode;
  }
}

function partyLabel(partyType: string, m: SellerParticipationMessages): string {
  switch (partyType) {
    case "platform": return m.termsPartyPlatform;
    case "seller": return m.termsPartySeller;
    case "partner": return m.termsPartyPartner;
    default: return partyType;
  }
}

function scopeLabel(kind: string, m: SellerParticipationMessages): string {
  switch (kind) {
    case "offer_id": return m.termsScopeOffer;
    case "bundle_revision": return m.termsScopeBundle;
    case "product_id": return m.termsScopeProduct;
    case "qualifying_product_quantities": return m.termsConditionProductQuantity;
    case "offer_sale_price": return m.termsConditionSalePrice;
    case "variant_id": return m.termsScopeVariant;
    case "brand_id": return m.termsScopeBrand;
    case "category_id": return m.termsScopeCategory;
    case "seller_party_id": return m.termsScopeSeller;
    default: return kind;
  }
}

function periodLabel(period: string | null, m: SellerParticipationMessages): string {
  switch (period) {
    case "day": return m.termsPeriodDay;
    case "week": return m.termsPeriodWeek;
    case "month": return m.termsPeriodMonth;
    default: return m.termsPeriodCampaign;
  }
}

function Row({ label, children }: { label: string; children: React.ReactNode }) {
  return (
    <div className="flex flex-wrap gap-x-2 text-sm">
      <dt className="text-muted">{label}:</dt>
      <dd className="font-medium">{children}</dd>
    </div>
  );
}

function GiftRows({ rows, currency, culture, m }: { rows: SellerParticipationGiftRow[]; currency: string; culture: string; m: SellerParticipationMessages }) {
  if (rows.length === 0) return null;
  return (
    <ul className="mt-1 space-y-1">
      {rows.map((row) => (
        <li key={row.rowId} className="text-sm">
          {row.rowKind === "bundle" ? m.termsGiftBundle : m.termsGiftOffer}
          {" · "}
          <span className="font-mono text-xs">{row.rowKind === "bundle" ? row.bundleId : row.offerId}</span>
          {row.rowKind === "bundle" && row.bundleRevision != null ? ` · #${qty(row.bundleRevision, culture)}` : null}
          {" · "}
          {m.termsQuantity}: {exactQuantity(row.quantity, row.quantityExact, culture)}
        </li>
      ))}
    </ul>
  );
}

function Caps({ caps, currency, culture, m, currencyScale }: { caps: SellerParticipationBenefitCap[]; currency: string; culture: string; m: SellerParticipationMessages; currencyScale: number | null }) {
  if (caps.length === 0) return null;
  return (
    <div className="mt-2">
      <p className="text-xs text-muted">{m.termsCaps}</p>
      <ul className="mt-1 space-y-1">
        {caps.map((cap) => (
          <li key={`${cap.benefitId}-${cap.unit}`} className="text-sm">
            {cap.unit === "money" ? m.termsMoneyCap : cap.unit === "quantity" ? m.termsQuantityCap : cap.unit === "points" ? m.termsPointsCap : m.termsCountCap}:{" "}
            {!cap.complete ? m.termsConditionMissing : cap.unit === "quantity"
              ? cap.quantityAmount === null ? m.termsUnlimited : cap.quantityAmountExact
              : cap.capAmount === null ? m.termsUnlimited : cap.unit === "money" ? minor(cap.capAmount, currency, culture, currencyScale) : qty(cap.capAmount, culture)}
          </li>
        ))}
      </ul>
    </div>
  );
}

function TierCaps({ caps, currency, culture, m, currencyScale }: { caps: SellerParticipationTierCap[]; currency: string; culture: string; m: SellerParticipationMessages; currencyScale: number | null }) {
  if (caps.length === 0) return null;
  return (
    <div className="mt-1">
      <p className="text-xs text-muted">{m.termsTierCaps}</p>
      <ul className="mt-1 space-y-1">
        {caps.map((cap) => (
          <li key={cap.capId} className="text-sm">
            {cap.unit === "money" ? m.termsMoneyCap : cap.unit === "points" ? m.termsPointsCap : m.termsCountCap}:{" "}
            {cap.capAmount === null ? m.termsUnlimited : cap.unit === "money" ? minor(cap.capAmount, currency, culture, currencyScale) : qty(cap.capAmount, culture)}
            {" · "}{cap.targetKind === "gift_row" ? m.termsTierGifts : cap.targetKind === "aggregate" ? m.termsAggregateCap : m.termsComponents}
            {cap.targetKind !== "aggregate" ? <>{" · "}<bdi className="font-mono text-xs">{cap.tierGiftId ?? cap.componentId ?? "—"}</bdi></> : null}
          </li>
        ))}
      </ul>
    </div>
  );
}

function TierDetails({ tier, currency, culture, m, currencyScale }: { tier: SellerParticipationTier; currency: string; culture: string; m: SellerParticipationMessages; currencyScale: number | null }) {
  const range = tier.basis === "spend"
    ? `${minor(tier.spendFromMinor, currency, culture, currencyScale)} — ${tier.spendToMinor != null ? minor(tier.spendToMinor, currency, culture, currencyScale) : "∞"}`
    : `${exactQuantity(tier.quantityFrom, tier.quantityFromExact, culture)} — ${tier.quantityTo != null ? exactQuantity(tier.quantityTo, tier.quantityToExact, culture) : "∞"}`;
  return (
    <li className="rounded-lg border border-gray-100 p-2">
      <div className="text-sm font-medium">
        {tier.basis === "spend" ? m.termsTierBasisSpend : m.termsTierBasisQuantity}
        {" · "}
        {m.termsFrom} {range}
      </div>
      {tier.components.length > 0 ? (
        <div className="mt-1">
          <p className="text-xs text-muted">{m.termsComponents}</p>
          <ul className="mt-1 space-y-1">
            {tier.components.map((component) => (
              <li key={component.componentId} className="text-sm">
                {component.componentKind === "percentage"
                  ? `${m.termsPercent}: ${bps(component.percentageBps, culture)}`
                  : `${m.termsAmount}: ${minor(component.amountMinor, currency, culture, currencyScale)}`}
              </li>
            ))}
          </ul>
        </div>
      ) : null}
      {tier.gifts.length > 0 ? (
        <div className="mt-1">
          <p className="text-xs text-muted">{m.termsTierGifts}</p>
          <GiftRows rows={tier.gifts} currency={currency} culture={culture} m={m} />
        </div>
      ) : null}
      <TierCaps caps={tier.caps} currency={currency} currencyScale={currencyScale} culture={culture} m={m} />
    </li>
  );
}

function BenefitDetails({ benefit, ordinal, currency, culture, m, currencyScale }: { benefit: SellerParticipationBenefit; ordinal: number; currency: string; culture: string; m: SellerParticipationMessages; currencyScale: number | null }) {
  const tiered = benefit.form === "tiered";
  return (
    <li className="rounded-xl border border-gray-100 bg-gray-50/50 p-3">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <p className="font-semibold text-gray-900">{benefitLabel(benefit.family, ordinal, culture, m)}</p>
        <span className="rounded-full bg-white px-2 py-0.5 text-xs text-gray-600">
          {tiered ? m.termsFormTiered : m.termsFormSingle}
        </span>
      </div>
      <dl className="mt-2 space-y-1">
        {!benefit.complete ? <p role="alert" className="text-sm text-muted">{m.termsConditionMissing}</p> : null}
        {benefit.quantityPrecision !== null ? <Row label={m.termsQuantityPrecision}>{benefit.quantityPrecision.toLocaleString(culture)}</Row> : null}
        {benefit.family === "percentage_off" ? (
          <Row label={m.termsPercent}>{bps(benefit.percentageBps ?? benefit.tiers[0]?.components[0]?.percentageBps, culture)}</Row>
        ) : null}
        {benefit.family === "fixed_amount_off" ? (
          <>
            <Row label={m.termsAmount}>{minor(benefit.amountMinor ?? benefit.tiers[0]?.components[0]?.amountMinor, currency, culture, currencyScale)}</Row>
            {benefit.fixedMode ? (
              <Row label={m.termsComponents}>
                {benefit.fixedMode === "per_unit" ? m.termsFixedPerUnit : benefit.fixedMode === "repeating_combination" ? m.termsFixedRepeatingCombination : m.termsFixedTotal}
              </Row>
            ) : null}
            {benefit.repeatStep != null ? <Row label={m.termsQuantity}>{exactQuantity(benefit.repeatStep, benefit.repeatStepExact, culture)}</Row> : null}
            {benefit.repeatCap != null ? <Row label={m.termsCapAmount}>{qty(benefit.repeatCap, culture)}</Row> : null}
          </>
        ) : null}
        {benefit.family === "set_price" ? (
          <>
            {benefit.setPriceScopeMode === "items" ? <Row label={m.termsSpecialPrice}>{m.termsItemsMatrix}</Row> : null}
            {benefit.bundlePriceMinor != null ? <Row label={m.termsBundlePrice}>{minor(benefit.bundlePriceMinor, currency, culture, currencyScale)}</Row> : null}
            {benefit.setPriceTargets.map((target) => (
              <div key={target.targetId} className="text-sm">
                {m.termsSpecialPrice}: {minor(target.specialPriceMinor, target.currency || currency, culture, !target.currency || target.currency === currency ? currencyScale : null)}
                {" · "}
                {target.targetKind === "bundle" ? <span>{m.termsScopeBundle} <bdi className="font-mono text-xs">{target.bundleId} · #{target.bundleRevision}</bdi></span>
                  : <bdi className="font-mono text-xs">{target.offerId}</bdi>}
              </div>
            ))}
          </>
        ) : null}
        {benefit.family === "gift_product" || benefit.family === "gift_bundle" || benefit.family === "gift_choice" ? (
          <>
            {benefit.family === "gift_bundle" ? (
              <Row label={m.termsGiftBundle}>
                <span className="font-mono text-xs">{benefit.bundleId ?? "—"}</span>
                {benefit.bundleRevision != null ? ` · #${qty(benefit.bundleRevision, culture)}` : null}
              </Row>
            ) : null}
            {benefit.family === "gift_choice" ? (
              <>
                <Row label={m.termsChooseCount}>{qty(benefit.chooseNCount ?? benefit.chooseCount, culture)}</Row>
                {benefit.bundlePriceMinor != null ? <Row label={m.termsBundlePrice}>{minor(benefit.bundlePriceMinor, currency, culture, currencyScale)}</Row> : null}
              </>
            ) : null}
            <GiftRows rows={benefit.giftItems} currency={currency} culture={culture} m={m} />
          </>
        ) : null}
        {benefit.family === "shipping_discount" ? (
          <>
            {benefit.shippingDiscountKind === "free" ? <Row label={m.termsShippingFree}>✓</Row> : null}
            {benefit.shippingDiscountKind === "percentage" ? <Row label={m.termsShippingPercentage}>{bps(benefit.shippingPercentageBps, culture)}</Row> : null}
            {benefit.shippingDiscountKind === "fixed" ? <Row label={m.termsShippingFixed}>{minor(benefit.shippingAmountMinor, currency, culture, currencyScale)}</Row> : null}
            <Row label={m.termsShippingMethods}>
              {benefit.shippingMethodScope === "all" ? m.termsShippingScopeAll : m.termsShippingScopeSelected}
            </Row>
            {benefit.shippingMethods.length > 0 ? (
              <Row label={m.termsShippingMethods}>
                <span className="font-mono text-xs">{benefit.shippingMethods.join(", ")}</span>
              </Row>
            ) : null}
          </>
        ) : null}
        {benefit.family === "cashback" ? (
          <>
            {benefit.creditKind === "percentage" || benefit.creditPercentageBps != null ? (
              <Row label={m.termsCreditPercentage}>{bps(benefit.creditPercentageBps, culture)}</Row>
            ) : null}
            {benefit.creditKind === "fixed" || benefit.creditAmountMinor != null ? (
              <Row label={m.termsCreditFixed}>{minor(benefit.creditAmountMinor, currency, culture, currencyScale)}</Row>
            ) : null}
            {benefit.creditExpiryDays != null ? (
              <Row label={m.termsCreditExpiryDays}>{qty(benefit.creditExpiryDays, culture)}</Row>
            ) : null}
          </>
        ) : null}
        {benefit.family === "loyalty_points" ? (
          <>
            {benefit.loyaltyAwardMode === "fixed" || benefit.loyaltyFixedPoints != null ? (
              <Row label={m.termsLoyaltyFixed}>{qty(benefit.loyaltyFixedPoints, culture)}</Row>
            ) : null}
            {benefit.loyaltyIncrementMinor != null ? (
              <Row label={m.termsLoyaltyIncrement}>{minor(benefit.loyaltyIncrementMinor, currency, culture, currencyScale)}</Row>
            ) : null}
            {benefit.loyaltyPointsPerIncrement != null ? (
              <Row label={m.termsLoyaltyPointsPerIncrement}>{qty(benefit.loyaltyPointsPerIncrement, culture)}</Row>
            ) : null}
          </>
        ) : null}
        {benefit.combinationItems.length > 0 ? (
          <div>
            <p className="text-xs text-muted">{m.termsCombinationItem}</p>
            <ul className="mt-1 space-y-1">
              {benefit.combinationItems.map((item) => (
                <li key={item.combinationItemId} className="text-sm">
                  <span className="font-mono text-xs">{item.productId}</span>
                  {" · "}
                  {m.termsQuantity}: {qty(item.requiredQuantity, culture)}
                </li>
              ))}
            </ul>
          </div>
        ) : null}
      </dl>
      {benefit.tiers.length > 0 ? (
        <div className="mt-2">
          <p className="mb-1 text-xs text-muted">
            {benefit.tierBasis === "spend" ? m.termsTierBasisSpend : m.termsTierBasisQuantity}
            {" · "}
            {benefit.tierMode === "cumulative" ? m.termsTierModeCumulative : m.termsTierModeFinal}
          </p>
          <ul className="space-y-2">
            {benefit.tiers.map((tier) => (
              <TierDetails key={tier.tierId} tier={tier} currency={currency} currencyScale={currencyScale} culture={culture} m={m} />
            ))}
          </ul>
        </div>
      ) : null}
      <Caps caps={benefit.caps} currency={currency} currencyScale={currencyScale} culture={culture} m={m} />
    </li>
  );
}

function LimitsDetails({ limits, currency, culture, m, currencyScale }: { limits: SellerParticipationLimits; currency: string; culture: string; m: SellerParticipationMessages; currencyScale: number | null }) {
  return (
    <dl className="space-y-1">
      <Row label={m.termsBudgetLimited}>
        {limits.budgetMode === "unlimited" ? m.termsBudgetUnlimited : minor(limits.budgetCapMinor, currency, culture, currencyScale)}
      </Row>
      {limits.maxCampaignOrders != null ? <Row label={m.termsMaxOrders}>{qty(limits.maxCampaignOrders, culture)}</Row> : null}
      {limits.maxUsesPerCustomer != null ? (
        <Row label={m.termsMaxUsesPerCustomer}>
          {qty(limits.maxUsesPerCustomer, culture)} · {periodLabel(limits.perCustomerPeriod, m)}
        </Row>
      ) : null}
      {limits.maxMonetaryPerOrderMinor != null ? (
        <Row label={m.termsMaxPerOrder}>{minor(limits.maxMonetaryPerOrderMinor, currency, culture, currencyScale)}</Row>
      ) : null}
      <Row label={limits.claimPolicy === "code" ? m.termsClaimCode : m.termsClaimAuto}>
        {limits.claimPolicy === "code" && limits.couponCode ? <span className="font-mono">{limits.couponCode}</span> : "✓"}
      </Row>
      {limits.funderLimits.length > 0 ? (
        <div>
          <p className="text-xs text-muted">{m.termsFunderLimits}</p>
          <ul className="mt-1 space-y-1">
            {limits.funderLimits.map((limit) => (
              <li key={limit.limitId} className="text-sm">
                {partyLabel(limit.funderKind, m)}
                {limit.partyId ? <span className="font-mono text-xs"> · {limit.partyId}</span> : null}
                {" · "}
                {minor(limit.capMinor, currency, culture, currencyScale)}
              </li>
            ))}
          </ul>
        </div>
      ) : null}
    </dl>
  );
}

function ScopeMemberPage({ sellerPartyId, requestId, terms, kind, selection, culture, m }: {
  sellerPartyId: string; requestId: string; terms: SellerParticipationTerms; kind: string;
  selection: SellerParticipationScopeReference; culture: string; m: SellerParticipationMessages;
}) {
  const [page, setPage] = useState(1);
  const [attempt, setAttempt] = useState(0);
  const [result, setResult] = useState<SellerParticipationScopePage | null>(null);
  const [failed, setFailed] = useState(false);
  const pages = Math.ceil(selection.memberCount / 20);
  useEffect(() => {
    let active = true;
    setResult(null);
    setFailed(false);
    void loadSellerParticipationScopePage(sellerPartyId, requestId, terms, kind, selection, page).then(
      value => { if (active) setResult(value); },
      () => { if (active) setFailed(true); },
    );
    return () => { active = false; };
  }, [sellerPartyId, requestId, terms, kind, selection, page, attempt]);
  return <div className="mt-2 space-y-2" data-testid="seller-participation-scope-page">
    {failed ? <div role="alert" className="text-sm text-muted">{m.loadFailed}{" "}
      <Button type="button" tone="secondary" onClick={() => setAttempt(n => n + 1)}>{m.retry}</Button>
    </div> : result?.page === page
      ? <div className="space-y-2">
        <p className="text-xs font-medium">{m.termsScopeSellerRelevant}</p>
        {result.sellerRelevantIds === null ? <p className="text-xs text-muted">{m.sourceError}</p>
          : <p className="break-all font-mono text-xs text-gray-600">{result.sellerRelevantIds.length > 0 ? result.sellerRelevantIds.join(", ") : "—"}</p>}
        <p className="text-xs font-medium">{m.termsScopeAuthoredPage}</p>
        <p className="break-all font-mono text-xs text-gray-600">{result.ids.join(", ")}</p>
      </div>
      : <p role="status" className="text-sm text-muted">{m.sourceLoading}</p>}
    <div className="flex flex-wrap items-center gap-2">
      <Button type="button" tone="secondary" disabled={page <= 1} onClick={() => setPage(n => n - 1)}>{m.previous}</Button>
      <span className="text-xs tabular-nums">{page.toLocaleString(culture)} / {pages.toLocaleString(culture)}</span>
      <Button type="button" tone="secondary" disabled={page >= pages} onClick={() => setPage(n => n + 1)}>{m.next}</Button>
    </div>
  </div>;
}

function ScopeDetails({ groups, terms, sellerPartyId, requestId, culture, m }: {
  groups: SellerParticipationScopeGroup[]; terms: SellerParticipationTerms; sellerPartyId?: string;
  requestId?: string; culture: string; m: SellerParticipationMessages;
}) {
  const [selected, setSelected] = useState<string | null>(null);
  if (groups.length === 0) return <p className="text-sm text-muted">—</p>;
  return (
    <ul className="space-y-2">
      {groups.map((group) => (
        <li key={group.kind}>
          <p className="text-sm font-medium">{scopeLabel(group.kind, m)}</p>
          {group.ids.length > 0 ? <p className="mt-0.5 break-all font-mono text-xs text-gray-600">{group.ids.join(", ")}</p> : null}
          {group.selections?.map(selection => (
            <div key={selection.selectionSetId} className="mt-2">
              <Button type="button" tone="secondary" disabled={!sellerPartyId || !requestId}
                onClick={() => setSelected(current => current === selection.selectionSetId ? null : selection.selectionSetId)}>
                {m.termsConditionMembers}: {selection.memberCount.toLocaleString(culture)}
              </Button>
              {selected === selection.selectionSetId && sellerPartyId && requestId ? <ScopeMemberPage
                key={terms.revisionId + ":" + terms.termsFingerprint + ":" + selection.selectionSetId + ":" + selection.setRevision}
                sellerPartyId={sellerPartyId} requestId={requestId} terms={terms} kind={group.kind}
                selection={selection} culture={culture} m={m} /> : null}
            </div>
          ))}
        </li>
      ))}
    </ul>
  );
}

function conditionOperatorLabel(operator: string | null, m: SellerParticipationMessages): string {
  switch (operator) {
    case "in": return m.termsOperatorIn;
    case "not_in": return m.termsOperatorNotIn;
    case "eq": return m.termsOperatorEq;
    case "neq": case "ne": return m.termsOperatorNeq;
    case "gt": return m.termsOperatorGt;
    case "gte": return m.termsOperatorGte;
    case "lt": return m.termsOperatorLt;
    case "lte": return m.termsOperatorLte;
    case "between": return m.termsOperatorBetween;
    case "all_of": return m.termsOperatorAllOf;
    default: return operator ?? "—";
  }
}

function conditionGroupLabel(operator: string | null, m: SellerParticipationMessages): string {
  switch (operator) {
    case "all": return m.termsConditionAll;
    case "any": return m.termsConditionAny;
    case "not": return m.termsConditionNot;
    default: return operator ?? m.termsConditionRule;
  }
}

function ConditionNodeView({ node, m, culture, labels }: { node: SellerParticipationConditionNode; m: SellerParticipationMessages; culture: string; labels: Record<string, string> }) {
  const isGroup = node.kind === "group";
  const title = isGroup
    ? conditionGroupLabel(node.operator, m)
    : `${m.termsConditionRule}: ${scopeLabel(node.fact ?? "", m)} — ${conditionOperatorLabel(node.operator, m)}`;
  return (
    <li className={isGroup ? "rounded-lg border border-gray-100 p-2" : "text-sm"}>
      <div className="flex flex-wrap items-center gap-2">
        <span className={isGroup ? "text-sm font-medium" : "text-sm"}>{title}</span>
        {node.excluding ? (
          <span className="rounded-full bg-red-50 px-2 py-0.5 text-xs text-red-700">{m.termsConditionExcluded}</span>
        ) : (
          <span className="rounded-full bg-green-50 px-2 py-0.5 text-xs text-green-700">{m.termsConditionIncluded}</span>
        )}
      </div>
      {!isGroup ? (
        <p className="mt-1 text-xs text-gray-600">
          {m.termsConditionMembers}: {node.memberCount}
          {node.includeDescendants ? ` · ${m.termsConditionIncludeDescendants}` : ""}
        </p>
      ) : null}
      {node.productQuantities ? (
        <ul className="mt-1 space-y-1 text-sm">
          {node.productQuantities.map(row => <li key={row.productId}>
            {labels[row.productId.toLowerCase()] ?? m.termsConditionProductIdentity}
            {" · "}{m.termsQuantity}: {row.requiredQuantity.toLocaleString(culture)}
          </li>)}
        </ul>
      ) : null}
      {node.bundleRevisions ? (
        <ul className="mt-1 space-y-1 text-sm">
          {node.bundleRevisions.map(row => <li key={row.bundleId + "@" + row.bundleRevision}>
            {m.termsScopeBundle} <bdi className="font-mono text-xs">{row.bundleId} · #{row.bundleRevision}</bdi>
          </li>)}
        </ul>
      ) : null}
      {node.salePrice ? (
        <p className="mt-1 text-sm tabular-nums">
          <bdi>{node.salePrice.threshold}{node.salePrice.upperThreshold !== null ? " – " + node.salePrice.upperThreshold : ""} {node.salePrice.currency}</bdi>
        </p>
      ) : null}
      {node.children.length > 0 ? (
        <ul className="mt-2 space-y-2">
          {node.children.map((child, index) => (
            <ConditionNodeView key={`${child.kind}-${child.fact ?? "group"}-${index}`} node={child} m={m} culture={culture} labels={labels} />
          ))}
        </ul>
      ) : null}
    </li>
  );
}

function ConditionsDetails({ conditions, m, culture }: { conditions: SellerParticipationConditionSummary; m: SellerParticipationMessages; culture: string }) {
  const labels = conditions.productLabels[culture.toLowerCase()] ?? Object.values(conditions.productLabels)[0] ?? {};
  if (!conditions.complete && conditions.root == null) return <p role="alert" className="text-sm text-muted">{m.termsConditionMissing}</p>;
  if (conditions.mode === "all_items") {
    return <p className="text-sm text-gray-700">{m.termsConditionsAllItems}</p>;
  }
  if (conditions.root == null) return <p className="text-sm text-muted">—</p>;
  return (
    <ul className="space-y-2">
      {!conditions.complete ? <li role="alert" className="text-sm text-muted">{m.termsConditionMissing}</li> : null}
      <ConditionNodeView node={conditions.root} m={m} culture={culture} labels={labels} />
    </ul>
  );
}

export function ParticipationTermsPanel({ terms, locale, m, sellerPartyId, requestId, giftReplacement }: Props) {
  const currency = terms.currency || terms.document.currency;
  const currencyScale = terms.currencyDecimalPlaces ?? null;
  const culture = locale.culture;
  const benefitLabels = new Map<string, string>(terms.document.benefits.map((benefit, index) =>
    [benefit.benefitId.toLowerCase(), benefitLabel(benefit.family, index + 1, culture, m)] as const));
  return (
    <section
      className="mt-6 rounded-2xl border border-gray-200 bg-gray-50/60 p-4"
      data-testid="seller-participation-terms"
    >
      <h3 className="text-base font-semibold text-gray-900">{m.termsHeading}</h3>
      {terms.termsFingerprint ? (
        <p className="mt-1 break-all font-mono text-[11px] text-gray-400">{terms.termsFingerprint}</p>
      ) : null}
      <dl className="mt-3 grid gap-3 text-sm sm:grid-cols-2">
        <Row label={m.termsRevision}>{qty(terms.revisionNumber, culture)}</Row>
        <Row label={m.termsLifecycle}>{terms.lifecycle}</Row>
        <Row label={m.termsCurrency}>{currency}</Row>
        <Row label={m.termsFrom}>{formatSellerParticipationDate(terms.effectiveFrom, locale)}</Row>
        <Row label={m.termsTo}>{formatSellerParticipationDate(terms.effectiveTo, locale)}</Row>
        {terms.participationDeadline ? (
          <Row label={m.deadline}>{formatSellerParticipationDate(terms.participationDeadline, locale, true)}</Row>
        ) : null}
      </dl>

      <div className="mt-4">
        <h4 className="text-sm font-semibold text-gray-800">{m.termsBenefits}</h4>
        {terms.document.benefits.length === 0 ? (
          <p className="mt-1 text-sm text-muted">—</p>
        ) : (
          <ul className="mt-2 space-y-2">
            {terms.document.benefits.map((benefit, index) => (
              <BenefitDetails key={benefit.benefitId} benefit={benefit} ordinal={index + 1} currency={currency} currencyScale={currencyScale} culture={culture} m={m} />
            ))}
          </ul>
        )}
      </div>

      <div className="mt-4">
        <h4 className="text-sm font-semibold text-gray-800">{m.termsFunding}</h4>
        {terms.document.fundingPlans.length === 0 ? (
          <p className="mt-1 text-sm text-muted">—</p>
        ) : (
          <ul className="mt-2 space-y-2">
            {terms.document.fundingPlans.map((plan) => (
              <li key={plan.planId} className="rounded-lg border border-gray-100 p-2 text-sm">
                <p className="font-medium">
                  {planScopeLabel(plan.planScope, m)}
                  {plan.benefitId ? (
                    <span className="text-xs text-gray-600">
                      {" · "}
                      {benefitLabels.get(plan.benefitId.toLowerCase()) ?? m.termsConditionMissing}
                    </span>
                  ) : null}
                  {" · "}
                  {planModeLabel(plan.mode, m)}
                </p>
                {plan.allocations.length > 0 ? (
                  <ul className="mt-1 space-y-1">
                    {plan.allocations.map((allocation) => (
                      <li key={allocation.allocationId} className="text-xs text-gray-600">
                        {partyLabel(allocation.partyType, m)}
                        {allocation.partyId ? <span className="font-mono"> · {allocation.partyId}</span> : null}
                        {" · "}
                        {m.termsShare}: {bps(allocation.shareBps ?? 10000, culture)}
                      </li>
                    ))}
                  </ul>
                ) : null}
              </li>
            ))}
          </ul>
        )}
      </div>

      {terms.document.limits ? (
        <div className="mt-4">
          <h4 className="text-sm font-semibold text-gray-800">{m.termsLimits}</h4>
          <div className="mt-2">
            <LimitsDetails limits={terms.document.limits} currency={currency} currencyScale={currencyScale} culture={culture} m={m} />
          </div>
        </div>
      ) : null}

      <div className="mt-4">
        <h4 className="text-sm font-semibold text-gray-800">{m.termsConditions}</h4>
        <div className="mt-2" data-testid="seller-participation-conditions">
          <ConditionsDetails conditions={terms.conditions} m={m} culture={culture} />
        </div>
      </div>

      <div className="mt-4">
        <h4 className="text-sm font-semibold text-gray-800">{m.termsItemScope}</h4>
        <div className="mt-2">
          <ScopeDetails key={terms.revisionId + ":" + terms.termsFingerprint} groups={terms.itemScope} terms={terms}
            sellerPartyId={sellerPartyId} requestId={requestId} culture={culture} m={m} />
        </div>
      </div>

      {giftReplacement ? <div className="mt-4" data-testid="seller-participation-gift-replacement-slot">{giftReplacement}</div> : null}
    </section>
  );
}
