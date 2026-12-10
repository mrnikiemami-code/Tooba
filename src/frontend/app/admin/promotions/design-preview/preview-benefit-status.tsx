"use client";

/**
 * TOOBA-S11-A — وضعیت کامل‌بودن مزایا + نمونه‌های توضیحی ترکیب سود.
 * منابع متنی از رجیستری زبان فعال با fallback می‌آیند؛ جهت و فرهنگ از همان رجیستری است.
 */

import { Badge, Card } from "../../../../design-system";
import { useRegistryLocale } from "../../../../lib/i18n/locale-context.tsx";
import { promotionEconomicMessagesFor, promotionEconomicText } from "../../../../lib/i18n/promotion-economic-messages.ts";
import { previewBenefitIssues, previewEveryUnitsGift, previewTierGiftOutcome } from "./preview-model-benefit-status.ts";
import type { PreviewReward } from "./preview-model-rewards.ts";
import { previewNewTierRow, type PreviewTierBenefit, type PreviewTierRow } from "./preview-model-tiers.ts";

const ISSUE_TEXT = {
  "no-benefits": "issueNoBenefits",
  "choice-empty": "issueChoiceEmpty",
  "choice-count": "issueChoiceCount",
  "pack-empty": "issuePackEmpty",
  "tier-overlap": "issueTierOverlap",
  "tier-empty": "issueTierEmpty",
  "bundle-offers": "issueBundleOffers",
  "funding-invalid": "issueFunding",
} as const;

const percentBenefit = (bps: number): PreviewTierBenefit =>
  ({ kind: "percentage", percentageBps: bps, amountMinor: null, giftOfferId: null, giftQty: null });
const giftBenefit = (qty: number): PreviewTierBenefit =>
  ({ kind: "gift-pack", percentageBps: null, amountMinor: null, giftOfferId: "offer-2", giftQty: qty });

function exampleTier(): PreviewTierRow {
  const tier = previewNewTierRow("example-tier", 30, null);
  return { ...tier, maxQuantity: 40, benefits: [percentBenefit(2000), giftBenefit(1)] };
}

export function PreviewBenefitStatus({ ruleId, rewards }: { ruleId: string; rewards: readonly PreviewReward[] }) {
  const registry = useRegistryLocale();
  const m = promotionEconomicMessagesFor(registry.locale.culture);
  const number = new Intl.NumberFormat(registry.locale.culture);
  const issues = previewBenefitIssues(rewards);
  const tierGift = previewTierGiftOutcome([exampleTier()], 35);
  const repeatedGifts = previewEveryUnitsGift(95, 30, null);

  return (
    <section dir={registry.locale.direction} lang={registry.locale.culture} className="min-w-0 space-y-2" data-testid="promotion-preview-benefit-status">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <p className="text-xs font-bold text-foreground" data-testid="promotion-preview-benefit-rule">
          {m.ruleReference}: <span dir="ltr" className="font-mono text-[11px] text-muted">{promotionEconomicText(m.ruleReferenceValue, { rule: ruleId })}</span>
        </p>
        <span data-testid="promotion-preview-benefit-validation-badge">
          <Badge tone={issues.length === 0 ? "success" : "warning"}>
            {issues.length === 0 ? m.validationComplete : promotionEconomicText(m.validationIssues, { count: number.format(issues.length) })}
          </Badge>
        </span>
      </div>
      {issues.length > 0 ? (
        <ul className="space-y-1 rounded-lg border border-warning/40 bg-warning/5 p-2 text-[11px] text-warning" data-testid="promotion-preview-benefit-issues">
          {issues.map((code) => <li key={code}>{m[ISSUE_TEXT[code]]}</li>)}
        </ul>
      ) : null}
      <div className="grid gap-2 sm:grid-cols-2" data-testid="promotion-preview-benefit-examples">
        <Card className="!p-2">
          <p className="text-[11px] font-bold text-foreground">{m.exampleTierTitle}</p>
          <p className="mt-1 text-[11px] leading-5 text-muted">{m.exampleTierBody}</p>
          <p className="mt-1 text-[11px] text-muted">
            {m.tierGiftCount}: <span className="font-bold text-foreground" data-testid="promotion-preview-example-tier-gifts">{number.format(tierGift.giftCount)}</span>
          </p>
        </Card>
        <Card className="!p-2">
          <p className="text-[11px] font-bold text-foreground">{m.exampleRepeatTitle}</p>
          <p className="mt-1 text-[11px] leading-5 text-muted">{m.exampleRepeatBody}</p>
          <p className="mt-1 text-[11px] text-muted">
            {m.purchasedUnits}: <span className="font-bold text-foreground">{number.format(95)}</span> · {m.tierGiftCount}:{" "}
            <span className="font-bold text-foreground" data-testid="promotion-preview-example-repeat-gifts">{number.format(repeatedGifts)}</span>
          </p>
        </Card>
      </div>
      <p className="text-[11px] text-muted">{m.giftExcludedNote} · {m.previewOnly}</p>
    </section>
  );
}
