"use client";

import { OperationalGiftCommitments } from "./preview-funding-gift-commitments.tsx";
import { useApprovedCatalog } from "./catalog-context.tsx";
import { useMemo } from "react";
import { Badge, MoneyInput } from "../../../design-system";
import { useRegistryLocale } from "../../../lib/i18n/locale-context.tsx";
import { resolveRegistryFixtureLabel } from "../../../lib/i18n/registry-locale-model.ts";
import { previewGiftValuationInputs, previewSellerLabels } from "./preview-model-participation.ts";
import { previewEffectiveFunding, previewGiftRowsBlocking, previewGiftValuationRows, previewSplitPartnerMinor, type PreviewFundingContext } from "./preview-funding-model.ts";
import { previewSplitFunding } from "./preview-model-money.ts";
import { partnerLabel } from "./preview-funding-labels.ts";
import { useSellerDisplayNames, usePartnerDisplayNames } from "./preview-item-scope-resolution.ts";
import type { PreviewCampaign } from "./preview-model.ts";
import type { PreviewReward } from "./preview-model-rewards.ts";
import { benefitTitle, giftTitle, giftStatusLabel, giftStatusTone } from "./preview-funding-labels.ts";
import type { Messages } from "./preview-funding-labels.ts";

/* ————————————————————— gift valuation ————————————————————— */

export function GiftValuationBlock({
  rewards, campaign, context, messages, culture, currency, currencyDecimals, moneyText, onRewardChange,
}: {
  rewards: PreviewReward[];
  campaign: PreviewCampaign;
  context: PreviewFundingContext;
  messages: Messages;
  culture: string;
  currency: string;
  currencyDecimals: number;
  moneyText: (minor: number | null) => string;
  onRewardChange?: (rewardId: string, updater: (reward: PreviewReward) => PreviewReward) => void;
}) {
  const catalog = useApprovedCatalog();
  const suppliers = useMemo(
    () => [...new Set(rewards.flatMap((reward) => previewGiftValuationInputs(reward, catalog).map((row) => row.supplierId)).filter((id): id is string => Boolean(id)))],
    [rewards, catalog],
  );
  const sellerNames = useSellerDisplayNames(suppliers, culture);
  const registry = useRegistryLocale();
  const partnerNames = usePartnerDisplayNames(useMemo(() => rewards.flatMap((reward) => {
    const effective = previewEffectiveFunding(
      { fundingPlanV2: campaign.fundingPlanV2, benefitFundingV2: campaign.benefitFundingV2, benefitId: reward.id },
      context,
      reward.funding,
    );
    return effective.ok ? effective.partners.map((partner) => partner.partnerId) : [];
  }), [rewards, campaign, context]), culture);

  const supplierLabel = (id: string | null): string => {
    if (!id) return messages.participationNameUnavailable;
    if (sellerNames[id]) return sellerNames[id]!;
    const labels = previewSellerLabels(id, catalog);
    const resolved = resolveRegistryFixtureLabel(labels, registry, "");
    return resolved && resolved !== id ? resolved : messages.participationNameUnavailable;
  };

  if (catalog.operational) return <OperationalGiftCommitments campaign={campaign} rewards={rewards} messages={messages}
    culture={culture} currency={currency} currencyDecimals={currencyDecimals} />;

  return (
    <div className="min-w-0 space-y-2" data-testid="gift-valuation">
      <h2 className="text-lg font-black text-foreground">{messages.giftValuationTitle}</h2>
      <p className="max-w-3xl text-[11px] text-muted">{messages.giftValuationPerGiftHint}</p>
      {rewards.map((reward) => {
        const inputs = previewGiftValuationInputs(reward, catalog);
        if (inputs.length === 0) return null;
        const effective = previewEffectiveFunding(
          { fundingPlanV2: campaign.fundingPlanV2, benefitFundingV2: campaign.benefitFundingV2, benefitId: reward.id },
          context,
          reward.funding,
        );
        const split = effective.ok ? effective.split : null;
        const marketplaceEditable = Boolean(onRewardChange) && context.edition !== "marketplace-seller" && split !== null && split.platformBps > 0 && Boolean(currency);
        const rows = previewGiftValuationRows(inputs, split, reward.design, { marketplaceEditable, currency: currency || null });
        const blocking = previewGiftRowsBlocking(rows);
        return (
          <div key={reward.id} className="min-w-0 space-y-1" data-testid={`gift-valuation-${reward.id}`}>
            <p className="text-xs font-bold text-foreground">{benefitTitle(reward, messages, culture)}</p>
            <div className="min-w-0 overflow-x-auto">
              <table className="w-full min-w-[36rem] border-collapse text-[11px]">
                <thead>
                  <tr className="text-muted">
                    <th className="px-1.5 py-1 text-start font-bold">{messages.giftValuationGiftColumn}</th>
                    <th className="px-1.5 py-1 text-start font-bold">{messages.giftValuationSupplierColumn}</th>
                    <th className="px-1.5 py-1 text-start font-bold">{messages.giftValuationQuantityColumn}</th>
                    <th className="px-1.5 py-1 text-start font-bold">{messages.giftValuationStatusColumn}</th>
                    <th className="px-1.5 py-1 text-start font-bold">{messages.giftValuationAuthorityColumn}</th>
                    <th className="px-1.5 py-1 text-start font-bold">{messages.giftValuationValueColumn}</th>
                    <th className="px-1.5 py-1 text-start font-bold">{messages.giftValuationShareColumn}</th>
                  </tr>
                </thead>
                <tbody>
                  {rows.map((row) => (
                    <tr key={row.key} className="border-t border-border align-top" data-testid={`gift-row-${row.key}`}>
                      <td className="px-1.5 py-1.5 break-words text-foreground">{giftTitle(row.title, registry, messages, catalog)}</td>
                      <td className="px-1.5 py-1.5 break-words text-muted">{row.supplierName || supplierLabel(row.supplierId)}</td>
                      <td className="px-1.5 py-1.5 tabular-nums text-muted">{new Intl.NumberFormat(culture).format(row.quantity)}</td>
                      <td className="px-1.5 py-1.5">
                        <Badge tone={giftStatusTone(row.status)}>{giftStatusLabel(row.status, messages)}</Badge>
                      </td>
                      <td className="px-1.5 py-1.5 text-muted">{row.authority === "marketplace" ? messages.fundingPayerPlatform : row.authority === "supplier" ? messages.giftValuationSupplier : messages.dash}</td>
                      <td className="px-1.5 py-1.5">
                        {row.editable ? (
                          <MoneyInput value={row.amountMinor} culture={culture} decimalPlaces={currencyDecimals}
                            testId={`gift-value-${row.key}`} ariaLabel={messages.giftValuationValueColumn}
                            onChange={(value) => {
                              if (!onRewardChange) return;
                              onRewardChange(reward.id, (current) => {
                                const design = current.design ?? {};
                                const existing = (design.giftValuations ?? []).filter((entry) => entry.key !== row.key);
                                const next = value !== null && Number.isSafeInteger(value) && value > 0
                                  ? [...existing, { key: row.key, amountMinor: value, currency, authority: "marketplace" as const }]
                                  : existing;
                                return { ...current, design: { ...design, giftValuationVersion: 2, giftValuations: next } };
                              });
                            }} />
                        ) : (
                          <span className="text-muted">{row.amountMinor !== null ? moneyText(row.amountMinor) : messages.dash}</span>
                        )}
                      </td>
                      <td className="px-1.5 py-1.5">
                        {row.status === "valued" && row.amountMinor !== null && split ? (() => {
                          const amounts = previewSplitFunding(row.amountMinor, split);
                          const partners = previewSplitPartnerMinor(amounts.partnerMinor, effective.partners);
                          if (!partners.reconciled) return <span className="text-muted">{messages.fundingUnavailable}</span>;
                          const parts = [
                            { label: messages.fundingPayerPlatform, amountMinor: amounts.platformMinor },
                            { label: messages.fundingPayerSeller, amountMinor: amounts.sellerMinor },
                            ...partners.rows.map(partner => ({ label: partnerLabel(partner.partnerId, registry, messages, partnerNames, context.operationalPartners), amountMinor: partner.amountMinor })),
                          ].filter(part => part.amountMinor > 0);
                          return <ul className="space-y-1">{parts.map((part, index) => <li key={index} className="flex flex-wrap justify-between gap-x-2"><span className="text-muted">{part.label}</span><span>{moneyText(part.amountMinor)}</span></li>)}</ul>;
                        })() : <span className="text-muted">{messages.dash}</span>}
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
            {blocking ? <p className="text-[11px] text-warning" data-testid={`gift-valuation-blocking-${reward.id}`}>{messages.fundingGiftUnvalued}</p> : null}
          </div>
        );
      })}
    </div>
  );
}
