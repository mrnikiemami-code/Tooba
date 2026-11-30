"use client";

/**
 * TOOBA-PROMOTION-P0 — پیشنهاد «زبانهٔ تخفیف پیشنهاد» برای صفحهٔ جزئیات آفر.
 *
 * این فایل هیچ مسیر/کامپوننت تولیدی را تغییر نمی‌دهد: یک ماکت از سرصفحهٔ آفر و زبانه‌های موجود
 * رسم می‌کند و زبانهٔ پیشنهادی «تخفیف‌ها» را با فهرست کمپین‌های مرتبط، اثر روی سبد تک‌کالا و
 * اقدام «ساخت تخفیف برای این پیشنهاد» نشان می‌دهد. زبان محتوا از ردیف‌های رجیستری DB می‌آید.
 */

import { useMemo, useState } from "react";
import { Badge, Button, Card } from "../../../../design-system";
import {
  PREVIEW_LANGUAGES,
  previewCartFacts,
  previewComputeReward,
  previewLineTotal,
  previewPattern,
  previewTextFor,
  previewWalk,
  type PreviewCampaign,
  type PreviewCartFixture,
  type PreviewLocale,
  type PreviewPattern,
} from "./preview-model.ts";
import { previewOffer } from "./preview-fixtures.ts";
import {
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

const RELATION_TONE = {
  direct: "success",
  category: "info",
  brand: "info",
  seller: "neutral",
  none: "neutral",
} as const;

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
  onNewDiscount,
}: {
  campaigns: readonly PreviewCampaign[];
  locale: PreviewLocale;
  messages: PreviewMessages;
  offerId: string;
  onNewDiscount: (offerId: string) => void;
}) {
  const [contentLanguageId, setContentLanguageId] = useState("lang-fa");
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
      titles: { fa: "سبد یک‌کالایی", en: "Single-item cart" },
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
  const existingTabs = [
    messages.offerTabGeneral,
    messages.offerTabPrice,
    messages.offerTabInventory,
    messages.offerTabFulfillment,
    messages.offerTabShipping,
  ];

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
          <p className="text-[11px] text-muted">{messages.offerTabExistingTabs}</p>
          <h3 className="text-base font-black text-foreground">{offerName || messages.offerHeadTitle}</h3>
          <p className="text-[11px] text-muted">{messages.offerHeadMeta}</p>

          <div role="tablist" aria-label={messages.offerTabTitle} className="flex flex-wrap gap-1 border-b border-border pb-1">
            {existingTabs.map((label) => (
              <span
                key={label}
                role="tab"
                aria-disabled="true"
                aria-selected="false"
                className="min-h-9 cursor-default rounded-lg px-2 py-1.5 text-xs font-bold text-muted"
              >
                {label}
              </span>
            ))}
            <span
              role="tab"
              aria-selected="true"
              className="-mb-1 inline-flex min-h-9 items-center rounded-t-lg border-b-2 border-primary px-2 py-1.5 text-xs font-black text-foreground"
            >
              {messages.offerTabDiscounts}
            </span>
          </div>

          <div className="flex flex-wrap items-center gap-1">
            <span className="text-[11px] font-bold text-muted">{messages.offerLanguageTabs}:</span>
            {PREVIEW_LANGUAGES.map((language) => {
              const id = language.languageId ?? "";
              const active = id === contentLanguageId;
              return (
                <Button
                  key={id}
                  type="button"
                  tone={active ? "primary" : "secondary"}
                  aria-pressed={active}
                  className="px-2 text-[11px]"
                  onClick={() => setContentLanguageId(id)}
                >
                  {language.nativeName}
                </Button>
              );
            })}
          </div>
          <p className="text-[11px] text-muted">{messages.offerLanguageNote}</p>
        </div>

        <div className="space-y-3 p-3">
          <div className="flex flex-wrap items-center justify-between gap-2">
            <h4 className="text-sm font-black text-foreground">{messages.offerPromotionsTitle}</h4>
            <Button type="button" onClick={() => onNewDiscount(activeOffer.id)} data-testid="promotion-preview-offer-new">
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
                  ? campaign.rewards
                      .map((reward) =>
                        previewComputeReward(reward, {
                          lines: singleCart.lines,
                          cartSubtotalMinor: previewLineTotal(singleCart.lines[0]!),
                          shippingCostMinor: singleCart.shippingCostMinor,
                          facts,
                        }),
                      )
                      .filter((outcome) => outcome.benefitMinor > 0)
                  : [];
                const benefit = fired.reduce((sum, outcome) => sum + outcome.benefitMinor, 0);
                return (
                  <li key={campaign.id} className="rounded-lg border border-border p-2">
                    <div className="flex flex-wrap items-center gap-1.5">
                      <span className="font-mono text-[10px] text-muted" dir="ltr">
                        {pattern?.id ?? campaign.patternId}
                      </span>
                      <span className="text-xs font-black text-foreground">
                        {previewTextFor(campaign.names, contentLanguageId) || campaign.id}
                      </span>
                      <Badge tone={previewStatusTone(campaign.status)}>{previewStatusLabel(campaign.status, locale)}</Badge>
                      <Badge tone={RELATION_TONE[relation]}>{messages[RELATION_KEYS[relation]]}</Badge>
                    </div>
                    <div className="mt-1 grid gap-1 text-[11px] text-muted sm:grid-cols-2">
                      <p>
                        {messages.funding}: {formatPreviewFundingSplit(campaign.rewards[0]?.funding ?? { platformBps: 0, sellerBps: 0, partnerBps: 0 }, locale)}
                      </p>
                      <p>
                        {messages.offerBenefitForThis}:{" "}
                        <span className="font-bold tabular-nums text-foreground">
                          {benefit > 0 ? formatPreviewMoney(benefit, locale) : messages.offerNoBenefit}
                        </span>
                      </p>
                    </div>
                    {campaign.status !== "active" ? (
                      <p className="mt-1 text-[11px] text-muted">{previewRejectionLabel("not-active", locale)}</p>
                    ) : null}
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
