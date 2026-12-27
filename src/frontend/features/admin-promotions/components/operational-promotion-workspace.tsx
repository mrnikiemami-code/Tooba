"use client";

import { ApprovedCatalogContext } from "../approved/catalog-context.tsx";
import { catalogForScope, createApprovedCatalogSnapshot, type ApprovedCatalogSnapshot, type CatalogLoad } from "../approved/catalog-snapshot.ts";
import { useCallback, useEffect, useMemo, useState } from "react";
import { ADMIN_ACTOR_STORAGE_KEY } from "../../../lib/admin/admin-result.ts";
import { ADMIN_DEV_ACTOR_EVENT, prepareAdminDevActor } from "../../../lib/admin/admin-dev-actor.ts";
import { useRegistryLocale } from "../../../lib/i18n/locale-context";
import { promotionPreviewOwnerText } from "../../../lib/i18n/promotion-preview-owner-messages.ts";
import { createAdminCampaignCustomerRequest } from "../api/campaign-customer-request.ts";
import { loadOperationalCatalog } from "../operational/operational-catalog.ts";
import { createPromotionWorkspaceController, type OperationalRuntime } from "../operational/operational-controller.ts";
import { isGuid } from "../operational/preview-ids.ts";
import { PromotionDesignPreviewScreen } from "../approved/design-preview-screen.tsx";
import { CampaignOwnershipScopeField } from "../approved/preview-basic.tsx";
import { previewMessages } from "../approved/preview-i18n.ts";
import { promotionPreviewMessagesFor } from "../../../lib/i18n/promotion-preview-messages.ts";
import { adminCommercialCampaignOwner, readAdminCampaignEdition } from "../api/commercial-campaign-api.ts";
import { Button } from "../../../design-system";
import type { SavedViewStore } from "../../../design-system/data-grid";
import { PromotionPartnerRuntimeContext, type PartnerRuntime } from "../approved/partner-runtime-context.tsx";
import { customerSelectionActorKey, customerSelectionOwnerKey } from "../approved/preview-customer-selection-reference.ts";

type ListScope = "platform" | "seller-owned";
const EMPTY_CATALOG = createApprovedCatalogSnapshot({ operational: true });

/** Operational admin screen: the approved campaign workspace bound to authoritative Host APIs. */
export function OperationalPromotionWorkspace({ createSavedViewStore }: { createSavedViewStore?: () => SavedViewStore } = {}) {
  const { locale } = useRegistryLocale();
  const [actor, setActor] = useState<string | null | undefined>(undefined);
  const [scope, setScope] = useState<ListScope>("platform");
  const [opened, setOpened] = useState<{ runtime: OperationalRuntime; id: string; ownerSellerId: string | null } | null>(null);
  const [loaded, setLoaded] = useState<CatalogLoad<OperationalRuntime> | null>(null);
  const [, setVersion] = useState(0);
  const [catalogAttempt, setCatalogAttempt] = useState(0);

  useEffect(() => {
    let current = true;
    const sync = () => {
      if (current) setActor(window.localStorage.getItem(ADMIN_ACTOR_STORAGE_KEY));
    };
    window.addEventListener("storage", sync);
    window.addEventListener(ADMIN_DEV_ACTOR_EVENT, sync);
    void prepareAdminDevActor().then(sync, sync);
    return () => {
      current = false;
      window.removeEventListener("storage", sync);
      window.removeEventListener(ADMIN_DEV_ACTOR_EVENT, sync);
    };
  }, []);

  const request = useMemo(() => (actor === undefined ? null : createAdminCampaignCustomerRequest(actor)), [actor]);

  const [editionAttempt, setEditionAttempt] = useState(0);
  const [editionResult, setEditionResult] = useState<{
    request: NonNullable<typeof request>; attempt: number; edition: "single-store" | "marketplace" | null;
  } | null>(null);
  useEffect(() => {
    if (!request) return;
    let current = true;
    void readAdminCampaignEdition(request).then(
      edition => { if (current) setEditionResult({ request, attempt: editionAttempt, edition }); },
      () => { if (current) setEditionResult({ request, attempt: editionAttempt, edition: null }); },
    );
    return () => { current = false; };
  }, [request, editionAttempt]);
  const activeEdition = editionResult?.request === request && editionResult.attempt === editionAttempt ? editionResult : null;
  const edition = activeEdition?.edition;
  const savedViewStore = useMemo(() => edition ? createSavedViewStore?.() : undefined, [actor, edition, createSavedViewStore]);
  const activeScope: ListScope = edition === "marketplace" && scope === "seller-owned" ? "seller-owned" : "platform";
  const changeScope = useCallback((next: ListScope) => {
    setScope(next);
    setOpened(null);
  }, []);

  const baseRuntime = useMemo<OperationalRuntime | null>(() => (request && edition ? {
    owner: adminCommercialCampaignOwner(null), request, locale: locale.culture, languageId: locale.languageId,
    edition: edition === "single-store" ? "single-store" : "marketplace-platform", sellerAuthorized: false,
    actorKey: actor?.trim() ? "admin:" + actor.trim() : undefined, listScope: "platform",
  } : null), [actor, request, locale.culture, locale.languageId, edition]);
  const runtime = useMemo<OperationalRuntime | null>(() => baseRuntime ? { ...baseRuntime, listScope: activeScope } : null, [baseRuntime, activeScope]);
  const openedForRuntime = opened && opened.runtime === runtime ? opened : null;
  const campaignId = openedForRuntime?.id ?? null;
  const rawOwnerSellerId = openedForRuntime?.ownerSellerId;
  const campaignOwnerSellerId = isGuid(rawOwnerSellerId) ? rawOwnerSellerId.toLowerCase() : null;
  // List ownership is a query filter, not an editor reference scope.
  const catalogRuntime = useMemo<OperationalRuntime | null>(() => !baseRuntime ? null : campaignOwnerSellerId
    ? { ...baseRuntime, owner: adminCommercialCampaignOwner(campaignOwnerSellerId), edition: "marketplace-seller" }
    : baseRuntime, [baseRuntime, campaignOwnerSellerId]);
  const partnerRuntime = useMemo<PartnerRuntime>(() => catalogRuntime ? {
    kind: "operational", request: catalogRuntime.request, lane: "admin", owner: catalogRuntime.owner,
    actorKey: customerSelectionActorKey(catalogRuntime.actorKey), ownerKey: customerSelectionOwnerKey(catalogRuntime.owner),
  } : { kind: "preview" }, [catalogRuntime]);

  const controller = useMemo(
    () => (runtime ? createPromotionWorkspaceController(runtime, () => setVersion((value) => value + 1)) : null),
    [runtime],
  );

  useEffect(() => {
    if (!catalogRuntime) return;
    let current = true;
    const publish = (catalog: ApprovedCatalogSnapshot | null, failed: boolean) => {
      if (!current) return;
      setLoaded(previous => failed && previous?.runtime === catalogRuntime && previous.campaignId === campaignId && previous.catalog
        ? { ...previous, failed: true } : { runtime: catalogRuntime, campaignId, catalog, failed });
    };
    void loadOperationalCatalog({ ...catalogRuntime, campaignId: campaignId ?? undefined, isCancelled: () => !current })
      .then(catalog => { if (catalog) publish(catalog, false); })
      .catch(() => publish(null, true));
    return () => { current = false; };
  }, [catalogRuntime, campaignId, catalogAttempt]);

  const handleCampaignOpened = useCallback((id: string, ownerSellerId?: string | null) => {
    if (!runtime) return;
    setOpened({ runtime, id, ownerSellerId: isGuid(ownerSellerId) ? ownerSellerId.toLowerCase() : null });
  }, [runtime]);
  const handleCampaignClosed = useCallback(() => setOpened(null), []);
  // A new actor/locale is rejected during render, before any effect runs. Keep the editor mounted
  // during a same-runtime campaign refresh, but never expose the previous campaign's audience.
  const active = loaded?.runtime === catalogRuntime && loaded?.campaignId === campaignId ? loaded : null;
  const catalog = useMemo(() => catalogForScope(loaded, catalogRuntime, campaignId), [loaded, catalogRuntime, campaignId]);
  if (activeEdition && !edition) {
    return <div className="space-y-2" role="alert">
      <p>{promotionPreviewOwnerText(locale.culture, "operationalListError")}</p>
      <Button type="button" tone="secondary" onClick={() => setEditionAttempt(value => value + 1)}>{promotionPreviewOwnerText(locale.culture, "operationalRetry")}</Button>
    </div>;
  }
  if (!runtime || !controller) {
    return <div className="space-y-2">
      <p role={active?.failed ? "alert" : "status"}>{promotionPreviewOwnerText(locale.culture, active?.failed ? "operationalListError" : "operationalListLoading")}</p>
      {active?.failed && activeScope === "seller-owned" ? <Button type="button" tone="secondary" onClick={() => changeScope("platform")}>{promotionPreviewMessagesFor(locale.culture).fundingPayerPlatform}</Button> : null}
    </div>;
  }
  return (
    <ApprovedCatalogContext.Provider value={catalog ?? EMPTY_CATALOG}>
    <PromotionPartnerRuntimeContext.Provider value={partnerRuntime}>
      <PromotionDesignPreviewScreen
        key={`${edition ?? ""}:${actor ?? ""}`} listScopeKey={activeScope}
        catalogReady={Boolean(active?.catalog && !active.failed)} catalogFailed={Boolean(active?.failed)}
        onRetryCatalog={() => setCatalogAttempt(value => value + 1)} savedViewStore={savedViewStore}
        ownerContext={edition === "single-store" ? { kind: "single-store" } : { kind: "marketplace-admin" }}
        ownerScopeControl={edition === "marketplace" ? <CampaignOwnershipScopeField scope={activeScope} locale={locale.culture}
          messages={previewMessages(locale.culture)} previewMessages={promotionPreviewMessagesFor(locale.culture)} onScopeChange={changeScope} /> : undefined}
        controller={controller}
        onCampaignOpened={handleCampaignOpened} onCampaignClosed={handleCampaignClosed}
      />
    </PromotionPartnerRuntimeContext.Provider>
    </ApprovedCatalogContext.Provider>
  );
}
