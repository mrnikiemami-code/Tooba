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
import { CampaignOwnerScopeField } from "../approved/preview-basic.tsx";
import { previewMessages } from "../approved/preview-i18n.ts";
import { promotionPreviewMessagesFor } from "../../../lib/i18n/promotion-preview-messages.ts";
import { adminCommercialCampaignOwner, readAdminCampaignEdition } from "../api/commercial-campaign-api.ts";
import { Button } from "../../../design-system";
import { PromotionPartnerRuntimeContext, type PartnerRuntime } from "../approved/partner-runtime-context.tsx";
import { customerSelectionActorKey, customerSelectionOwnerKey } from "../approved/preview-customer-selection-reference.ts";

/** Operational admin screen: the approved campaign workspace bound to authoritative Host APIs. */
export function OperationalPromotionWorkspace() {
  const { locale } = useRegistryLocale();
  const [actor, setActor] = useState<string | null | undefined>(undefined);
  const [ownerScope, setOwnerScope] = useState<{ actor: string | null; sellerId: string | null } | null>(null);
  const changeOwner = useCallback((sellerId: string | null) => {
    if (actor !== undefined) setOwnerScope({ actor, sellerId });
  }, [actor]);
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
  const ownerSellerId = edition === "marketplace" && ownerScope?.actor === actor ? ownerScope?.sellerId ?? null : null;

  const runtime = useMemo<OperationalRuntime | null>(() => (request && edition ? {
    owner: adminCommercialCampaignOwner(ownerSellerId),
    request,
    locale: locale.culture,
    languageId: locale.languageId,
    edition: edition === "single-store" ? "single-store" : ownerSellerId ? "marketplace-seller" : "marketplace-platform",
    sellerAuthorized: false,
    actorKey: actor?.trim() ? "admin:" + actor.trim() : undefined,
  } : null), [actor, request, locale.culture, locale.languageId, ownerSellerId, edition]);

  const partnerRuntime = useMemo<PartnerRuntime>(() => runtime ? {
    kind: "operational",
    request: runtime.request,
    lane: "admin",
    owner: runtime.owner,
    actorKey: customerSelectionActorKey(runtime.actorKey),
    ownerKey: customerSelectionOwnerKey(runtime.owner),
  } : { kind: "preview" }, [runtime]);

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
  if (activeEdition && !edition) {
    return <div className="space-y-2" role="alert">
      <p>{promotionPreviewOwnerText(locale.culture, "operationalListError")}</p>
      <Button type="button" tone="secondary" onClick={() => setEditionAttempt(value => value + 1)}>{promotionPreviewOwnerText(locale.culture, "operationalRetry")}</Button>
    </div>;
  }
  if (!runtime || !controller || !catalog) {
    return <div className="space-y-2">
      <p role={active?.failed ? "alert" : "status"}>{promotionPreviewOwnerText(locale.culture, active?.failed ? "operationalListError" : "operationalListLoading")}</p>
      {active?.failed && ownerSellerId ? <Button type="button" tone="secondary" onClick={() => changeOwner(null)}>{promotionPreviewMessagesFor(locale.culture).fundingPayerPlatform}</Button> : null}
    </div>;
  }
  return (
    <ApprovedCatalogContext.Provider value={catalog}>
    {active?.failed ? <p role="alert">{promotionPreviewOwnerText(locale.culture, "operationalOpenError")}</p> : null}
    <PromotionPartnerRuntimeContext.Provider value={partnerRuntime}>
      <PromotionDesignPreviewScreen
        key={ownerSellerId ?? "platform"}
        ownerContext={edition === "single-store" ? { kind: "single-store" } : { kind: "marketplace-admin" }}
        ownerScopeControl={edition === "marketplace" ? <CampaignOwnerScopeField ownerId={ownerSellerId} locale={locale.culture}
          messages={previewMessages(locale.culture)} previewMessages={promotionPreviewMessagesFor(locale.culture)} onOwnerChange={changeOwner} /> : undefined}
        controller={controller}
        onCampaignOpened={handleCampaignOpened}
      />
    </PromotionPartnerRuntimeContext.Provider>
    </ApprovedCatalogContext.Provider>
  );
}
