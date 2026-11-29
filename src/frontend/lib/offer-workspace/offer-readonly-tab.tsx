import type { ReactNode } from "react";
import type { OfferWorkspaceDetail, OfferTabId, OfferShippingTypeOption, OfferShippingMethodOption } from "./types";
import type { OfferWorkspaceMessages } from "./messages";
import type { OfferFormatters } from "./i18n";
import { statusLabel } from "./model";
import { SectionTitle, FieldRow } from "./tab-shared";
import { DiscountsTab } from "./gated-tabs";
import styles from "./offer-workspace.module.css";

type Props = {
  tab: OfferTabId; detail: OfferWorkspaceDetail; t: OfferWorkspaceMessages; format: OfferFormatters;
  shippingTypes: OfferShippingTypeOption[]; shippingTypeLabel?: string;
  selectedMethods: OfferShippingMethodOption[]; shippingLoading: boolean; extra?: ReactNode;
};

// A read projection, not a disabled editor. No mutation callback or input is accepted.
export function OfferReadOnlyTab({ tab, detail: d, t, format: f, shippingTypes, shippingTypeLabel, selectedMethods, shippingLoading, extra }: Props) {
  const number = (n: number | null | undefined) => n == null ? "—" : f.number(n);
  const field = (label: string, value: ReactNode) => <FieldRow label={label} value={value ?? "—"} />;
  const card = (title: string, body: ReactNode) => <section className={styles.card}><header className={styles.cardHd}><SectionTitle title={title} /></header><div className={styles.cardBd}>{body}</div></section>;
  const grid = (children: ReactNode) => <div className={styles.formGrid}>{children}</div>;
  const channel = ({ Marketplace: t.channelMarketplace, Direct: t.channelDirect, Agency: t.channelAgency, Corporate: t.channelCorporate, Affiliate: t.channelAffiliate, Api: t.channelApi } as Record<string, string>)[d.channel] ?? d.channel;
  let content: ReactNode = null;
  switch (tab) {
    case "identity":
      content = card(t.identityTitle, grid(<>
        {field(t.seller, d.sellerDisplayName || d.sellerPartyId)}
        {field(t.channel, channel)}
        {field(t.product, d.productTitle)}
        {field(t.variant, d.variantLabel || d.variantCode || t.variantUnnamed)}
        {field(t.sellerSku, <span data-testid="offer-seller-sku" dir="ltr">{d.sellerSku || "—"}</span>)}
      </>)); break;
    case "pricing": {
      const prices = d.prices ?? [];
      content = card(t.pricingTitle, prices.length ? <div className="overflow-x-auto"><table className={styles.table}><thead><tr><th>{t.pricingCurrency}</th><th>{t.pricingAmount}</th><th>{t.pricingStatus}</th></tr></thead><tbody>
        {prices.map(row => <tr key={row.priceId}><td>{f.currencyName(row.currency) || row.currency}</td><td>{f.money(row.amount, row.currency)}</td><td>{row.status === "Retired" ? t.pricingRetired : statusLabel(t, row.status)}</td></tr>)}
      </tbody></table></div> : d.amount != null ? grid(<>{field(t.pricingCurrency, d.currency)}{field(t.pricingAmount, f.money(d.amount, d.currency))}</>) : <p>{t.pricingNoPrices}</p>); break;
    }
    case "discounts": content = <DiscountsTab t={t} />; break;
    case "inventory":
      content = card(t.inventoryTitle, <>
        {grid(<>{field(t.inventoryPhysical, number(d.onHand))}{field(t.inventoryReserved, number(d.reserved))}{field(t.inventoryAvailable, number(d.availableUnits))}{field(t.inventoryOfferedQuantity, number(d.offeredQuantity))}</>)}
        {d.inventoryLocations.length ? <div className="overflow-x-auto"><table className={styles.table}><thead><tr><th>{t.inventoryLocation}</th><th>{t.inventoryOnHand}</th><th>{t.inventoryReserved}</th><th>{t.inventoryAvailable}</th></tr></thead><tbody>
          {d.inventoryLocations.map(row => <tr key={row.stockItemId}><td>{row.locationName || row.locationCode}</td><td>{number(row.onHand)}</td><td>{number(row.reserved)}</td><td>{number(row.available)}</td></tr>)}
        </tbody></table></div> : <p>{t.inventoryEmpty}</p>}
      </>); break;
    case "shipping": {
      const type = shippingTypes.find(row => row.shippingTypeId === d.fulfillmentShippingTypeId);
      content = card(t.shippingTitle, <>
        {grid(<>{field(t.shippingResponsibility, d.fulfillmentResponsibility === "Seller" ? t.shippingSeller : d.fulfillmentResponsibility === "Platform" ? t.shippingPlatform : t.shippingUnassigned)}
        {field(t.shippingType, type?.label || shippingTypeLabel || (d.fulfillmentShippingTypeId ? shippingLoading ? t.loading : t.dataUnavailable : t.shippingUnassigned))}
        {field(t.shippingMode, d.fulfillmentShippingMode === "Specific" ? t.shippingModeSpecific : t.shippingModeAuto)}</>)}
        {d.fulfillmentShippingMode === "Specific" ? <div className={styles.field}><span className={styles.fieldLabel}>{t.shippingMethods}</span>{d.fulfillmentShippingMethodIds.length ? d.fulfillmentShippingMethodIds.map(id => {
          const method = selectedMethods.find(row => row.methodId === id);
          return <span className={styles.chip} key={id}>{method?.label || (shippingLoading ? t.loading : t.shippingMethodStale)}{method ? <span dir="ltr"> {method.serviceCode}{method.optionCode ? ":" + method.optionCode : ""}</span> : null}</span>;
        }) : <span>{t.shippingNoSelection}</span>}</div> : null}
      </>); break;
    }
    case "conditions":
      content = <>{card(t.quantityTitle, grid(<>{field(t.unit, d.productUnitName || d.productUnitCode)}{field(t.precision, f.integer(d.unitQuantityDecimalPlaces))}{field(t.step, number(d.unitQuantityStep))}{field(t.rounding, d.unitRoundingMode === "Nearest" ? t.roundingNearest : d.unitRoundingMode)}{field(t.minQty, number(d.minimumOrderQuantity))}{field(t.maxQty, number(d.maximumOrderQuantity))}</>))}
        {card(t.returnPolicy, grid(<>{field(t.returnPolicy, d.returnPolicyChoice === "Custom" ? t.returnCustom : d.returnPolicyChoice === "NonReturnable" ? t.returnNonReturnable : d.returnPolicyChoice === "Default" ? t.returnDefault : d.returnPolicyChoice)}{d.returnPolicyChoice === "Custom" ? field(t.returnCustomDays, number(d.customReturnWindowDays)) : d.returnPolicyChoice === "Default" ? field(t.returnWindowHint, number(d.defaultReturnWindowDays)) : null}</>))}
        {card(t.lifecycle, field(t.lifecycle, statusLabel(t, d.status)))}</>; break;
  }
  return <div className={styles.stack} data-testid="offer-view-fields">{content}{extra ? <fieldset disabled className="m-0 min-w-0 border-0 p-0">{extra}</fieldset> : null}</div>;
}
