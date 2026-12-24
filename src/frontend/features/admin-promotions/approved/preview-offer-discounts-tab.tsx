"use client";

/**
 * TOOBA-PROMOTION-P0 — پیشنهاد «زبانهٔ تخفیف پیشنهاد» برای صفحهٔ جزئیات آفر.
 *
 * هفت زبانهٔ موجودِ فضای کار آفر حفظ می‌شود و «تخفیف‌ها» به‌عنوان پیشنهاد در همان ترتیب
 * نمایش داده می‌شود. مجوز نویسندگی و حالت فقط‌خواندنی دروازهٔ ساخت/اتصال را صریح می‌کنند؛
 * هیچ مسیر یا کامپوننت تولیدی تغییر نمی‌کند.
 */

import { useApprovedCatalog } from "./catalog-context.tsx";
import { previewLocaleLanguageId } from "./preview-model-language.ts";
import { useMemo, useState } from "react";
import { Badge, Button, Card, Checkbox, Select } from "../../../design-system";
import {
  PREVIEW_LANGUAGES,
  previewCampaignRules,
  previewCartFacts,
  previewComputeReward,
  previewLineTotal,
  previewPattern,
  previewTextFor,
  previewTreeStats,
  previewWalk,
  type PreviewCampaign,
  type PreviewCartFixture,
  type PreviewLocale,
  type PreviewPattern,
} from "./preview-model.ts";
import {
  formatPreviewDateRange,
  formatPreviewFundingSplit,
  formatPreviewMoney,
  previewRejectionLabel,
  previewStatusLabel,
  previewStatusTone,
  type PreviewMessages,
} from "./preview-i18n.ts";

type Relation = "direct" | "category" | "brand" | "seller" | "none";

const RELATION_KEYS = {
  direct: "offerTargetBadge",
  category: "offerTargetViaCategory",
  brand: "offerTargetViaBrand",
  seller: "offerTargetViaSeller",
  none: "offerNoDirectTarget",
} as const satisfies Record<Relation, keyof PreviewMessages>;

const RELATION_TONE = { direct: "success", category: "info", brand: "info", seller: "neutral", none: "neutral" } as const;

const TAB_KEYS = [
  "offerTabIdentity",
  "offerTabPricing",
  "offerTabDiscounts",
  "offerTabInventory",
  "offerTabShipping",
  "offerTabConditions",
  "offerTabHistory",
] as const satisfies readonly (keyof PreviewMessages)[];

function relationOf(campaign: PreviewCampaign, offer: { id: string; categoryId: string; brandId: string; sellerPartyId: string }): Relation {
  const found: Relation[] = [];
  previewWalk(campaign.condition, (node) => {
    if (node.kind !== "predicate" || node.value.kind !== "set") return;
    const values = node.value.values;
    if (node.field === "offerId" && values.includes(offer.id)) found.push("direct");
    if (node.field === "categoryId" && values.includes(offer.categoryId)) found.push("category");
    if (node.field === "brandId" && values.includes(offer.brandId)) found.push("brand");
    if (node.field === "sellerPartyId" && values.includes(offer.sellerPartyId)) found.push("seller");
  });
  for (const reward of campaign.rewards) {
    if (!("target" in reward)) {
      if (reward.kind === "bundle-price" && reward.bundleOfferIds.includes(offer.id)) found.push("direct");
      continue;
    }
    if (reward.target.kind === "all") continue;
    if (reward.target.kind === "offer" && reward.target.ids.includes(offer.id)) found.push("direct");
    if (reward.target.kind === "category" && reward.target.ids.includes(offer.categoryId)) found.push("category");
    if (reward.target.kind === "brand" && reward.target.ids.includes(offer.brandId)) found.push("brand");
    if (reward.target.kind === "seller" && reward.target.ids.includes(offer.sellerPartyId)) found.push("seller");
  }
  if (found.includes("direct")) return "direct";
  if (found.includes("category")) return "category";
  if (found.includes("brand")) return "brand";
  if (found.includes("seller")) return "seller";
  return "none";
}

export function PreviewOfferDiscountsTab({
  campaigns,
  locale,
  messages,
  offerId,
  readOnly = false,
  onNewDiscount,
  onView,
}: {
  campaigns: readonly PreviewCampaign[];
  locale: PreviewLocale;
  messages: PreviewMessages;
  offerId: string;
  readOnly?: boolean;
  onNewDiscount: (offerId: string) => void;
  onView?: (campaignId: string) => void;
}) {
  const { previewOffer } = useApprovedCatalog();
  const [contentLanguageId, setContentLanguageId] = useState("lang-fa");
  const [authoringPermission, setAuthoringPermission] = useState(true);
  const canAuthor = authoringPermission && !readOnly;
  const offer = previewOffer(offerId);
  const activeOffer = offer ?? {
    id: offerId,
    labels: { "lang-fa": offerId, "lang-en": offerId },
    categoryId: "",
    brandId: "",
    sellerPartyId: "",
    unitPriceMinor: 0,
  };

  const related = campaigns
    .map((campaign) => ({ campaign, relation: relationOf(campaign, activeOffer) }))
    .filter((row) => row.relation !== "none");

  const singleCart = useMemo<PreviewCartFixture>(
    () => ({
      id: `cart-offer-${activeOffer.id}`,
      titles: { "lang-fa": "سبد یک‌کالایی", "lang-en": "Single-item cart" },
      lines: [
        {
          id: "line-1",
          offerId: activeOffer.id,
          variantId: "variant-1",
          categoryId: activeOffer.categoryId,
          brandId: activeOffer.brandId,
          sellerPartyId: activeOffer.sellerPartyId,
          unitPriceMinor: activeOffer.unitPriceMinor,
          quantity: 1,
          titles: activeOffer.labels,
        },
      ],
      shippingCostMinor: 450_000,
      shippingMethod: "express",
      paymentMethod: "wallet",
      market: "iran",
      salesChannel: "web",
      customerSegment: "new",
      membershipTier: "basic",
      firstPurchase: true,
      lifetimeOrderCount: 0,
      lifetimeSpendMinor: 0,
      dayOfWeek: "mon",
      organizationPartyIds: [],
      couponCode: null,
    }),
    [activeOffer],
  );

  const facts = previewCartFacts(singleCart, null);
  const offerName = previewTextFor(activeOffer.labels, contentLanguageId);

  return (
    <section className="space-y-3" data-testid="promotion-preview-offer-discounts">
      <div className="flex flex-wrap items-start justify-between gap-2">
        <div>
          <h2 className="text-lg font-black text-foreground">{messages.offerTabTitle}</h2>
          <p className="mt-1 max-w-3xl text-xs text-muted">{messages.offerTabSubtitle}</p>
        </div>
        <Badge tone="warning">{messages.offerTabProposalBadge}</Badge>
      </div>

      <Card className="!p-0">
        <div className="space-y-2 border-b border-border p-3">
          <p className="text-[11px] text-muted">{messages.offerTabParityNote}</p>
          <h3 className="text-base font-black text-foreground">{offerName || messages.offerHeadTitle}</h3>
          <p className="text-[11px] text-muted">{messages.offerHeadMeta}</p>

          <div role="tablist" aria-label={messages.offerTabTitle} className="flex flex-wrap gap-1 border-b border-border pb-1">
            {TAB_KEYS.map((key) => {
              const selected = key === "offerTabDiscounts";
              return (
                <span
                  key={key}
                  role="tab"
                  aria-selected={selected}
                  className={selected ? "-mb-1 inline-flex min-h-9 items-center rounded-t-lg border-b-2 border-primary px-2 py-1.5 text-xs font-black text-foreground" : "min-h-9 cursor-default rounded-lg px-2 py-1.5 text-xs font-bold text-muted"}
                >
                  {messages[key]}
                </span>
              );
            })}
          </div>

          <div className="grid gap-2 sm:grid-cols-2">
            <div className="flex flex-wrap items-center gap-1">
              <span className="text-[11px] font-bold text-muted">{messages.offerLanguageTabs}:</span>
              {PREVIEW_LANGUAGES.map((language) => {
                const id = language.languageId ?? "";
                const active = id === contentLanguageId;
                return (
                  <Button key={id} type="button" tone={active ? "primary" : "secondary"} aria-pressed={active} className="px-2 text-[11px]" onClick={() => setContentLanguageId(id)}>
                    {language.nativeName}
                  </Button>
                );
              })}
            </div>
            <div className="flex flex-wrap items-center gap-2">
              <Select value={readOnly ? "readonly" : authoringPermission ? "authoring" : "readonly"} onChange={(event) => setAuthoringPermission(event.target.value === "authoring")} disabled={readOnly} aria-label={messages.offerPermissionLabel}>
                <option value="authoring">{messages.offerPermissionAuthoring}</option>
                <option value="readonly">{messages.offerPermissionReadonly}</option>
              </Select>
              {readOnly ? <Checkbox label={messages.readOnlyBadge} checked disabled onChange={() => undefined} /> : null}
            </div>
          </div>
          {!canAuthor ? <p role="note" className="rounded-lg border border-warning/40 bg-warning/10 px-2 py-1 text-[11px] font-bold text-warning">{messages.offerReadonlyGate}</p> : null}
          <p className="text-[11px] text-muted">{messages.offerLanguageNote}</p>
        </div>

        <div className="space-y-3 p-3">
          <div className="flex flex-wrap items-center justify-between gap-2">
            <h4 className="text-sm font-black text-foreground">{messages.offerPromotionsTitle}</h4>
            <Button type="button" disabled={!canAuthor} onClick={() => onNewDiscount(activeOffer.id)} data-testid="promotion-preview-offer-new">
              {messages.offerNewDiscount}
            </Button>
          </div>

          {related.length === 0 ? (
            <p className="rounded-lg border border-dashed border-border p-3 text-xs text-muted">{messages.offerPromotionsEmpty}</p>
          ) : (
            <ul className="space-y-2">
              {related.map(({ campaign, relation }) => {
                const pattern: PreviewPattern | undefined = previewPattern(campaign.patternId);
                const fired = campaign.status === "active"
                  ? previewCampaignRules(campaign).flatMap((rule) =>
                      rule.rewards
                        .map((reward) =>
                          previewComputeReward(reward, {
                            lines: singleCart.lines,
                            cartSubtotalMinor: previewLineTotal(singleCart.lines[0]!),
                            shippingCostMinor: singleCart.shippingCostMinor,
                            facts,
                          }),
                        )
                        .filter((outcome) => outcome.benefitMinor > 0),
                    )
                  : [];
                const benefit = fired.reduce((sum, outcome) => sum + outcome.benefitMinor, 0);
                const rules = previewCampaignRules(campaign);
                const leafCount = rules.reduce((sum, rule) => sum + previewTreeStats(rule.condition).predicateCount, 0);
                return (
                  <li key={campaign.id} className="rounded-lg border border-border p-2">
                    <div className="flex flex-wrap items-center gap-1.5">
                      <span className="text-[10px] text-muted">{pattern ? previewTextFor(pattern.titles, previewLocaleLanguageId(locale)) : messages.dash}</span>
                      <span className="text-xs font-black text-foreground">{previewTextFor(campaign.names, contentLanguageId) || campaign.id}</span>
                      <Badge tone={previewStatusTone(campaign.status)}>{previewStatusLabel(campaign.status, locale)}</Badge>
                      <Badge tone={RELATION_TONE[relation]}>{messages[RELATION_KEYS[relation]]}</Badge>
                      <Badge tone="neutral">{messages.offerConditional}</Badge>
                    </div>
                    <div className="mt-1 grid gap-1 text-[11px] text-muted sm:grid-cols-2">
                      <p>{messages.offerEffectiveDates}: {campaign.validFrom && campaign.validTo ? formatPreviewDateRange(campaign.validFrom, campaign.validTo, locale) : messages.dash}</p>
                      <p>{messages.offerConditionSummary}: {leafCount}</p>
                      <p>{messages.offerBenefitSummary}: <span className="font-bold text-foreground">{campaign.rewards.length}</span></p>
                      <p>{messages.funding}: {formatPreviewFundingSplit(campaign.rewards[0]?.funding ?? { platformBps: 0, sellerBps: 0, partnerBps: 0 }, locale)}</p>
                      <p>{messages.offerBenefitForThis}: <span className="font-bold tabular-nums text-foreground">{benefit > 0 ? formatPreviewMoney(benefit, locale) : messages.offerNoBenefit}</span></p>
                    </div>
                    <div className="mt-1 flex flex-wrap items-center gap-1">
                      <Button type="button" tone="ghost" className="px-2 text-[11px]" onClick={() => onView?.(campaign.id)}>
                        {messages.offerViewAction}
                      </Button>
                      {campaign.status !== "active" ? <span className="text-[11px] text-muted">{previewRejectionLabel("not-active", locale)}</span> : null}
                    </div>
                  </li>
                );
              })}
            </ul>
          )}

          <p className="text-[11px] text-muted">{messages.offerStackingNote}</p>
          <p className="text-[11px] text-muted">{messages.offerTabNote}</p>
        </div>
      </Card>
    </section>
  );
}
