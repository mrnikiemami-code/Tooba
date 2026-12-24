"use client";

import { ApprovedCatalogContext } from "../approved/catalog-context.tsx";
import { catalogForScope, type ApprovedCatalogSnapshot, type CatalogLoad } from "../approved/catalog-snapshot.ts";
import { useCallback, useEffect, useMemo, useState } from "react";
import { ADMIN_ACTOR_STORAGE_KEY } from "../../../lib/admin/admin-result.ts";
import { useRegistryLocale } from "../../../lib/i18n/locale-context";
import { promotionPreviewOwnerText } from "../../../lib/i18n/promotion-preview-owner-messages.ts";
import { createAdminCampaignCustomerRequest } from "../api/campaign-customer-request.ts";
import { loadOperationalCatalog } from "../operational/operational-catalog.ts";
import { createPromotionWorkspaceController, type OperationalRuntime } from "../operational/operational-controller.ts";
import { PromotionDesignPreviewScreen } from "../approved/design-preview-screen.tsx";
import { PromotionPartnerRuntimeContext } from "../approved/partner-runtime-context.tsx";

/** Operational admin screen: the approved campaign workspace bound to authoritative Host APIs. */
export function OperationalPromotionWorkspace() {
  const { locale } = useRegistryLocale();
  const [actor, setActor] = useState<string | null | undefined>(undefined);
  const [opened, setOpened] = useState<{ runtime: OperationalRuntime; id: string } | null>(null);
  const [loaded, setLoaded] = useState<CatalogLoad<OperationalRuntime> | null>(null);
  const [, setVersion] = useState(0);

  useEffect(() => {
    const sync = () => setActor(window.localStorage.getItem(ADMIN_ACTOR_STORAGE_KEY));
    sync();
    window.addEventListener("storage", sync);
    return () => window.removeEventListener("storage", sync);
  }, []);

  const request = useMemo(() => (actor === undefined ? null : createAdminCampaignCustomerRequest(actor)), [actor]);

  const runtime = useMemo<OperationalRuntime | null>(() => (request ? {
    owner: { kind: "platform" },
    request,
    locale: locale.culture,
    languageId: locale.languageId,
    edition: "marketplace-platform",
  } : null), [request, locale.culture, locale.languageId]);

  const controller = useMemo(
    () => (runtime ? createPromotionWorkspaceController(runtime, () => setVersion((value) => value + 1)) : null),
    [runtime],
  );

  const campaignId = opened && opened.runtime === runtime ? opened.id : null;
  useEffect(() => {
    if (!runtime) return;
    let current = true;
    const publish = (catalog: ApprovedCatalogSnapshot | null, failed: boolean) => {
      if (!current) return;
      setLoaded(previous => failed && previous?.runtime === runtime && previous.catalog
        ? { ...previous, failed: true } : { runtime, campaignId, catalog, failed });
    };
    void loadOperationalCatalog({ ...runtime, campaignId: campaignId ?? undefined, isCancelled: () => !current })
      .then(catalog => { if (catalog) publish(catalog, false); })
      .catch(() => publish(null, true));
    return () => { current = false; };
  }, [runtime, campaignId]);

  const handleCampaignOpened = useCallback((id: string) => {
    if (runtime) setOpened({ runtime, id });
  }, [runtime]);
  // A new actor/locale is rejected during render, before any effect runs. Keep the editor mounted
  // during a same-runtime campaign refresh, but never expose the previous campaign's audience.
  const active = loaded?.runtime === runtime ? loaded : null;
  const catalog = useMemo(() => catalogForScope(loaded, runtime, campaignId), [loaded, runtime, campaignId]);
  if (!runtime || !controller || !catalog) {
    return <p role={active?.failed ? "alert" : "status"}>{promotionPreviewOwnerText(locale.culture, active?.failed ? "operationalListError" : "operationalListLoading")}</p>;
  }
  return (
    <ApprovedCatalogContext.Provider value={catalog}>
    {active?.failed ? <p role="alert">{promotionPreviewOwnerText(locale.culture, "operationalOpenError")}</p> : null}
    <PromotionPartnerRuntimeContext.Provider value={{ kind: "operational", request: runtime.request }}>
      <PromotionDesignPreviewScreen
        ownerContext={{ kind: "marketplace-admin" }}
        controller={controller}
        onCampaignOpened={handleCampaignOpened}
      />
    </PromotionPartnerRuntimeContext.Provider>
    </ApprovedCatalogContext.Provider>
  );
}
