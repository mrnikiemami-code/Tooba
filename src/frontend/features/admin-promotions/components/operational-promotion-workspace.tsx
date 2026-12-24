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

  useEffect(() => {
    if (!runtime) return;
    let current = true;
    void configureOperationalCatalog({ ...runtime, isCancelled: () => !current })
      .then(() => { if (current) setVersion((value) => value + 1); });
    return () => { current = false; };
  }, [runtime]);

  const handleCampaignOpened = useCallback((id: string) => { setCampaignId(id); }, []);

  useEffect(() => {
    if (!runtime || !campaignId) return;
    let current = true;
    void configureOperationalCatalog({ ...runtime, campaignId, isCancelled: () => !current })
      .then(() => { if (current) setVersion((value) => value + 1); });
    return () => { current = false; };
  }, [runtime, campaignId]);

  if (!runtime || !controller) {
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
