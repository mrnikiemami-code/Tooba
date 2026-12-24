"use client";

import { useCallback, useEffect, useMemo, useState } from "react";
import { ADMIN_ACTOR_STORAGE_KEY } from "../../../lib/admin/admin-result.ts";
import { useRegistryLocale } from "../../../lib/i18n/locale-context";
import { promotionPreviewOwnerText } from "../../../lib/i18n/promotion-preview-owner-messages.ts";
import { createAdminCampaignCustomerRequest } from "../api/campaign-customer-request.ts";
import { configureOperationalCatalog } from "../operational/operational-catalog.ts";
import { createPromotionWorkspaceController, type OperationalRuntime } from "../operational/operational-controller.ts";
import { PromotionDesignPreviewScreen } from "../approved/design-preview-screen.tsx";
import { PromotionPartnerRuntimeContext } from "../approved/partner-runtime-context.tsx";

/** Operational admin screen: the approved campaign workspace bound to authoritative Host APIs. */
export function OperationalPromotionWorkspace() {
  const { locale } = useRegistryLocale();
  const [actor, setActor] = useState<string | null | undefined>(undefined);
  const [campaignId, setCampaignId] = useState<string | null>(null);
  const [catalogReady, setCatalogReady] = useState(false);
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

  // A changed actor/runtime (or locale) invalidates the already-applied catalog: gate the screen so no
  // previous actor's rows are shown while the new provider loads. Opening a campaign is not a reset —
  // the screen stays mounted so an in-progress draft is never dropped.
  useEffect(() => { setCatalogReady(false); }, [runtime]);

  // One init path. The operational catalog is applied for the current runtime/campaign and the
  // approved screen mounts only after the first successful application. A single cancellation flag per
  // run prevents a superseded run (runtime or campaign changed mid-flight) from publishing stale rows,
  // and a campaign-scoped refresh re-applies the provider in the background without unmounting.
  useEffect(() => {
    if (!runtime) return;
    let current = true;
    void configureOperationalCatalog({ ...runtime, campaignId: campaignId ?? undefined, isCancelled: () => !current })
      .then(() => { if (current) { setCatalogReady(true); setVersion((value) => value + 1); } });
    return () => { current = false; };
  }, [runtime, campaignId]);

  const handleCampaignOpened = useCallback((id: string) => { setCampaignId(id); }, []);

  if (!runtime || !controller || !catalogReady) {
    return <p role="status">{promotionPreviewOwnerText(locale.culture, "operationalListLoading")}</p>;
  }
  return (
    <PromotionPartnerRuntimeContext.Provider value={{ kind: "operational", request: runtime.request }}>
      <PromotionDesignPreviewScreen
        ownerContext={{ kind: "marketplace-admin" }}
        controller={controller}
        onCampaignOpened={handleCampaignOpened}
      />
    </PromotionPartnerRuntimeContext.Provider>
  );
}
