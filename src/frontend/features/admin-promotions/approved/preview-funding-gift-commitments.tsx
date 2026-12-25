"use client";
import { Badge } from "../../../design-system";
import { useRegistryLocale } from "../../../lib/i18n/locale-context.tsx";
import { useApprovedCatalog } from "./catalog-context.tsx";
import { useSellerDisplayNames, usePartnerDisplayNames } from "./preview-item-scope-resolution.ts";
import { benefitTitle, giftTitle, giftStatusLabel, partnerLabel, type Messages } from "./preview-funding-labels.ts";
import type { PreviewCampaign } from "./preview-model.ts";
import type { PreviewReward } from "./preview-model-rewards.ts";

/** Exact formatting of 64-bit minor amounts using the active currency registry's precision. */
function formatMinor(value: string, scale: number, culture: string): string {
  const digits = value.padStart(scale + 1, "0");
  const whole = scale ? digits.slice(0, -scale) : digits;
  const format = new Intl.NumberFormat(culture, { maximumFractionDigits: 0 });
  const integer = format.format(BigInt(whole));
  if (!scale) return integer;
  const separator = new Intl.NumberFormat(culture).formatToParts(1.1).find(part => part.type === "decimal")?.value ?? ".";
  const fractionFormat = new Intl.NumberFormat(culture, { useGrouping: false });
  return integer + separator + digits.slice(-scale).split("").map(digit => fractionFormat.format(Number(digit))).join("");
}

export function OperationalGiftCommitments({ campaign, rewards, messages, culture, currency, currencyDecimals }: {
  campaign: PreviewCampaign; rewards: PreviewReward[]; messages: Messages; culture: string; currency: string; currencyDecimals: number;
}) {
  const registry = useRegistryLocale();
  const catalog = useApprovedCatalog();
  const rows = campaign.status === "draft" ? [] : campaign.giftCommitments ?? [];
  const sellerNames = useSellerDisplayNames([...new Set(rows.map(row => row.supplierPartyId))], culture);
  const partnerNames = usePartnerDisplayNames([...new Set(rows.flatMap(row => row.shares.flatMap(share => share.partyType === "partner" && share.partyId ? [share.partyId] : [])))], culture);
  const valueLabel = (value: string, code: string) => code === currency && Number.isSafeInteger(currencyDecimals) && currencyDecimals >= 0 && currencyDecimals <= 28
    ? formatMinor(value, currencyDecimals, culture) + " " + code : messages.fundingUnavailable;
  return <div className="min-w-0 space-y-2" data-testid="gift-valuation">
    <h2 className="text-lg font-black">{messages.giftValuationTitle}</h2>
    {rows.length === 0 ? <p className="text-xs text-warning" data-testid="gift-valuation-pending">{messages.fundingGiftUnvalued}</p> :
      <div className="min-w-0 overflow-x-auto"><table className="w-full min-w-[36rem] border-collapse text-[11px]">
        <thead><tr className="text-muted">
          {[messages.giftValuationGiftColumn, messages.giftValuationSupplierColumn, messages.giftValuationQuantityColumn,
            messages.giftValuationStatusColumn, messages.giftValuationAuthorityColumn, messages.giftValuationValueColumn,
            messages.giftValuationShareColumn].map((label, index) => <th key={index} className="px-1.5 py-1 text-start font-bold">{label}</th>)}
        </tr></thead>
        <tbody>{rows.map(row => {
          const reward = rewards.find(item => item.id.toLowerCase() === row.benefitId);
          const gift = reward?.design?.giftItems?.find(item => item.rowId?.toLowerCase() === row.giftItemId);
          const tierGift = reward && (reward.kind === "quantity-tier" || reward.kind === "spend-tier")
            ? reward.tiers.flatMap(tier => tier.benefits ?? []).find(gift => gift.giftRowId?.toLowerCase() === row.tierGiftId) : undefined;
          const title = gift?.productTitle ?? tierGift?.giftMeta?.productTitle ?? row.referenceOfferId;
          return <tr key={row.commitmentId} className="border-t border-border align-top" data-testid="gift-frozen-commitment">
            <td className="px-1.5 py-1.5 break-words">{reward ? <span className="block font-bold">{benefitTitle(reward, messages, culture)}</span> : null}{giftTitle(title, registry, messages, catalog)}</td>
            <td className="px-1.5 py-1.5">{sellerNames[row.supplierPartyId] ?? messages.participationNameUnavailable}</td>
            <td className="px-1.5 py-1.5 tabular-nums">{new Intl.NumberFormat(culture, { maximumFractionDigits: 6 }).format(row.quantity)}</td>
            <td className="px-1.5 py-1.5"><Badge tone="success">{giftStatusLabel("valued", messages)}</Badge></td>
            <td className="px-1.5 py-1.5">{row.authority === "marketplace" ? messages.fundingPayerPlatform : messages.giftValuationSupplier}</td>
            <td className="px-1.5 py-1.5 tabular-nums" data-price-id={row.priceId} data-reference-offer-id={row.referenceOfferId}>
              <span className="block">{valueLabel(row.totalMinor, row.currency)}</span>
              <span className="text-muted">{valueLabel(row.unitPriceMinor, row.currency)} × {new Intl.NumberFormat(culture, { maximumFractionDigits: 6 }).format(row.quantity)}</span>
            </td>
            <td className="px-1.5 py-1.5"><ul className="space-y-1">{row.shares.map(share => <li key={share.allocationId} className="flex justify-between gap-2">
              <span>{share.partyType === "platform" ? messages.fundingPayerPlatform : share.partyType === "seller" ? messages.fundingPayerSeller : partnerLabel(share.partyId ?? "", registry, messages, partnerNames, true)}</span>
              <span>{valueLabel(share.shareAmountMinor, row.currency)}</span>
            </li>)}</ul></td>
          </tr>;
        })}</tbody>
      </table></div>}
  </div>;
}
