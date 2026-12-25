"use client";

import { useCallback, useEffect, useMemo, useState } from "react";
import {
  ApprovedCatalogContext,
  catalogForScope,
  createPromotionWorkspaceController,
  createScopedCampaignCustomerRequest,
  loadOperationalCatalog,
  PromotionDesignPreviewScreen,
  PromotionPartnerRuntimeContext,
  type ApprovedCatalogSnapshot,
  type CatalogLoad,
  type OperationalRuntime,
} from "../../../features/admin-promotions";
import { useRegistryLocale } from "../../../lib/i18n/locale-context";
import { promotionCustomerMessagesFor } from "../../../lib/i18n/promotion-customer-messages.ts";
import { promotionPreviewOwnerText } from "../../../lib/i18n/promotion-preview-owner-messages.ts";
import { ACTOR_STORAGE_KEY, SELLER_PARTY_STORAGE_KEY, sellerHeaders } from "../seller-api";

type Scope = { seller: string; actor: string | null };
const guid = (v: string | null): v is string => v !== null && /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(v)
  && v !== "00000000-0000-0000-0000-000000000000";
function current(): Scope | null {
  const seller = window.localStorage.getItem(SELLER_PARTY_STORAGE_KEY);
  const actor = window.localStorage.getItem(ACTOR_STORAGE_KEY);
  return guid(seller) && (actor === null || guid(actor)) ? { seller, actor } : null;
}

type Request = (path: string, init: RequestInit) => Promise<Response>;

/** Seller lane mounts the same approved eight-tab workspace; Host resolves seller identity and ownership. */
function SellerOperationalWorkspace({ scope, request }: { scope: Scope; request: Request }) {
  const { locale } = useRegistryLocale();
  const [opened, setOpened] = useState<{ runtime: OperationalRuntime; id: string } | null>(null);
  const [loaded, setLoaded] = useState<CatalogLoad<OperationalRuntime> | null>(null);
  const [, setVersion] = useState(0);
  const runtime = useMemo<OperationalRuntime>(() => ({
    owner: { kind: "seller" },
    request,
    locale: locale.culture,
    languageId: locale.languageId,
    edition: "marketplace-seller",
    sellerAuthorized: true,
    authenticatedSellerPartyId: scope.seller,
    lane: "seller",
  }), [request, locale.culture, locale.languageId, scope.seller]);
  const controller = useMemo(
    () => createPromotionWorkspaceController(runtime, () => setVersion((value) => value + 1)),
    [runtime],
  );
  const campaignId = opened && opened.runtime === runtime ? opened.id : null;
  useEffect(() => {
    let currentRun = true;
    const publish = (catalog: ApprovedCatalogSnapshot | null, failed: boolean) => {
      if (!currentRun) return;
      setLoaded(previous => failed && previous?.runtime === runtime && previous.catalog
        ? { ...previous, failed: true } : { runtime, campaignId, catalog, failed });
    };
    void loadOperationalCatalog({
      ...runtime,
      sellerId: scope.seller,
      campaignId: campaignId ?? undefined,
      isCancelled: () => !currentRun,
    })
      .then(catalog => { if (catalog) publish(catalog, false); })
      .catch(() => publish(null, true));
    return () => { currentRun = false; };
  }, [runtime, campaignId, scope.seller]);
  const handleCampaignOpened = useCallback((id: string) => setOpened({ runtime, id }), [runtime]);
  const active = loaded?.runtime === runtime ? loaded : null;
  const catalog = useMemo(() => catalogForScope(loaded, runtime, campaignId), [loaded, runtime, campaignId]);
  if (!catalog) {
    return <div className="space-y-2">
      <p role={active?.failed ? "alert" : "status"}>{promotionPreviewOwnerText(locale.culture, active?.failed ? "operationalListError" : "operationalListLoading")}</p>
    </div>;
  }
  return (
    <ApprovedCatalogContext.Provider value={catalog}>
      {active?.failed ? <p role="alert">{promotionPreviewOwnerText(locale.culture, "operationalOpenError")}</p> : null}
      <PromotionPartnerRuntimeContext.Provider value={{ kind: "operational", request, lane: "seller", sellerId: scope.seller }}>
        <PromotionDesignPreviewScreen
          ownerContext={{ kind: "marketplace-seller", sellerId: scope.seller }}
          controller={controller}
          onCampaignOpened={handleCampaignOpened}
        />
      </PromotionPartnerRuntimeContext.Provider>
    </ApprovedCatalogContext.Provider>
  );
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
  return <SellerOperationalWorkspace key={JSON.stringify([scope.seller, scope.actor])} scope={scope} request={request} />;
}
