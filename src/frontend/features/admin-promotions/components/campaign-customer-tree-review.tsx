"use client";

import { useEffect, useMemo, useState } from "react";
import { ADMIN_ACTOR_STORAGE_KEY } from "../../../lib/admin/admin-result.ts";
import { useRegistryLocale } from "../../../lib/i18n/locale-context";
import { promotionCustomerMessagesFor } from "../../../lib/i18n/promotion-customer-messages.ts";
import { createAdminCampaignCustomerRequest } from "../api/campaign-customer-request.ts";
import type { CampaignCustomerTreeScope } from "../api/campaign-customer-selection-api.ts";
import { CampaignCustomerTreeEditor } from "./campaign-customer-tree-editor.tsx";

/** Explicit admin review entry point: real authorized campaign only, initial mount is read-only. */
export function CampaignCustomerTreeReview({ scope }: { scope: CampaignCustomerTreeScope }) {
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
  if (!request) return <p role="status">{copy.preparingSelection}</p>;
  return <CampaignCustomerTreeEditor scope={scope} request={request} authorityKey={actor ?? "authenticated-session"} />;
}
