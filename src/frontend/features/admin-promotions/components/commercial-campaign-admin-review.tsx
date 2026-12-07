"use client";

import { useEffect, useMemo, useState } from "react";
import { ADMIN_ACTOR_STORAGE_KEY } from "../../../lib/admin/admin-result.ts";
import { useRegistryLocale } from "../../../lib/i18n/locale-context";
import { promotionCustomerMessagesFor } from "../../../lib/i18n/promotion-customer-messages.ts";
import { createAdminCampaignCustomerRequest } from "../api/campaign-customer-request.ts";
import type { CampaignCustomerOwner } from "../api/campaign-customer-selection-api.ts";
import { CommercialCampaignWorkspace } from "./commercial-campaign-workspace.tsx";

export function CommercialCampaignAdminReview({ owner }: { owner: Extract<CampaignCustomerOwner, { kind: "platform" | "admin-seller" }> }) {
  const { locale } = useRegistryLocale();
  const copy = promotionCustomerMessagesFor(locale.culture);
  const [actor, setActor] = useState<string | null | undefined>(undefined);
  useEffect(() => {
    const sync = () => setActor(window.localStorage.getItem(ADMIN_ACTOR_STORAGE_KEY));
    sync();
    window.addEventListener("storage", sync);
    return () => window.removeEventListener("storage", sync);
  }, []);
  const request = useMemo(() => actor === undefined ? null : createAdminCampaignCustomerRequest(actor), [actor]);
  return request ? <CommercialCampaignWorkspace owner={owner} request={request} authorityKey={actor ?? "authenticated-session"} />
    : <p role="status">{copy.preparingSelection}</p>;
}
