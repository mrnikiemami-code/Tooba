"use client";

import { useEffect, useMemo, useState } from "react";
import { ADMIN_ACTOR_STORAGE_KEY } from "../../../lib/admin/admin-result.ts";
import { useRegistryLocale } from "../../../lib/i18n/locale-context";
import { promotionCustomerMessagesFor } from "../../../lib/i18n/promotion-customer-messages.ts";
import { createAdminCampaignCustomerRequest } from "../api/campaign-customer-request.ts";
import { CampaignContractWorkspace } from "./campaign-contract-workspace.tsx";

/** Operational admin screen for S11 promotion contracts (admin actor header from shared admin storage). */
export function CampaignContractAdminScreen() {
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
  return request ? <CampaignContractWorkspace owner={{ kind: "platform" }} request={request} authorityKey={actor ?? "authenticated-session"} />
    : <p role="status">{copy.preparingSelection}</p>;
}
