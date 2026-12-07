"use client";

import { useEffect, useMemo, useState } from "react";
import { CommercialCampaignWorkspace, createScopedCampaignCustomerRequest } from "../../../features/admin-promotions";
import { useRegistryLocale } from "../../../lib/i18n/locale-context";
import { promotionCustomerMessagesFor } from "../../../lib/i18n/promotion-customer-messages.ts";
import { ACTOR_STORAGE_KEY, SELLER_PARTY_STORAGE_KEY, sellerHeaders } from "../seller-api";

type Scope = { seller: string; actor: string | null };
const guid = (v: string | null): v is string => v !== null && /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(v)
  && v !== "00000000-0000-0000-0000-000000000000";
function current(): Scope | null {
  const seller = window.localStorage.getItem(SELLER_PARTY_STORAGE_KEY);
  const actor = window.localStorage.getItem(ACTOR_STORAGE_KEY);
  return guid(seller) && (actor === null || guid(actor)) ? { seller, actor } : null;
}

/** Never falls back to the demo/default seller. Host still resolves actual actor, owner and grants. */
export function SellerCommercialCampaignReview() {
  const { locale } = useRegistryLocale();
  const copy = promotionCustomerMessagesFor(locale.culture);
  const [scope, setScope] = useState<Scope | null | undefined>(undefined);
  useEffect(() => {
    const sync = () => setScope(current());
    sync();
    window.addEventListener("storage", sync);
    window.addEventListener("tooba.story.scope.changed", sync);
    return () => {
      window.removeEventListener("storage", sync);
      window.removeEventListener("tooba.story.scope.changed", sync);
    };
  }, []);
  const request = useMemo(() => scope ? createScopedCampaignCustomerRequest(() => {
    const active = current();
    return active?.seller === scope.seller && active.actor === scope.actor;
  }, () => sellerHeaders(scope.seller, scope.actor)) : null, [scope?.seller, scope?.actor]);
  if (scope === undefined) return <p role="status">{copy.preparingSelection}</p>;
  if (!scope || !request) return <p role="alert">{copy.selectionDenied}</p>;
  return <CommercialCampaignWorkspace owner={{ kind: "seller" }} authenticatedSellerPartyId={scope.seller}
    authorityKey={JSON.stringify([scope.seller, scope.actor])} request={request} />;
}
