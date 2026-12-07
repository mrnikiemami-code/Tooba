"use client";

import { useEffect, useMemo, useState } from "react";
import { Button } from "../../../design-system";
import { useRegistryLocale } from "../../../lib/i18n/locale-context";
import { promotionCustomerMessagesFor } from "../../../lib/i18n/promotion-customer-messages.ts";
import { ADMIN_ACTOR_STORAGE_KEY } from "../../../lib/admin/admin-result.ts";
import { createCampaignCustomerSelectionApi, CampaignCustomerApiError, type CampaignCustomerScope, type CampaignCustomerCommitted } from "../api/campaign-customer-selection-api.ts";
import { createAdminCampaignCustomerRequest } from "../api/campaign-customer-request.ts";
import { CampaignCustomerMultiSelect } from "./campaign-customer-multi-select.tsx";

/** Explicit S07 review surface for an existing owner-authorized persisted direct criterion only.
 * Initial mount is GET-only; there are no fixtures, seeds, tree saves or implicit edits. */
export function CampaignCustomerSelectionReview({ scope }: { scope: CampaignCustomerScope }) {
  const { locale } = useRegistryLocale();
  const copy = promotionCustomerMessagesFor(locale.culture);
  const [actor, setActor] = useState<string | null | undefined>(undefined);
  const [attempt, setAttempt] = useState(0);
  const [committed, setCommitted] = useState<CampaignCustomerCommitted | null>(null);
  const [error, setError] = useState<unknown>(null);
  useEffect(() => {
    const sync = () => setActor(window.localStorage.getItem(ADMIN_ACTOR_STORAGE_KEY));
    sync();
    window.addEventListener("storage", sync);
    return () => window.removeEventListener("storage", sync);
  }, [attempt]);
  const request = useMemo(() => actor === undefined ? null : createAdminCampaignCustomerRequest(actor), [actor]);
  const scopeKey = JSON.stringify(scope);
  useEffect(() => {
    if (!request) return;
    let stale = false;
    setError(null);
    setCommitted(null);
    const api = createCampaignCustomerSelectionApi(scope, request);
    void api.committed().then(value => { if (!stale) setCommitted(value); })
      .catch(reason => { if (!stale) setError(reason); });
    return () => { stale = true; };
  }, [request, attempt, scopeKey]);

  return <section className="max-w-xl space-y-4 rounded-ds border border-border bg-surface p-4" dir={locale.direction} lang={locale.culture} data-testid="s07-customer-selection-review">
    <h1 className="text-lg font-semibold">{copy.directCustomerSelection}</h1>
    <p className="text-sm text-muted">{copy.useQuickAndAdvancedSearch}</p>
    {error ? <div role="alert" className="space-y-2">
      <p>{error instanceof CampaignCustomerApiError && [401, 403, 404].includes(error.status)
        ? copy.selectionDenied : copy.selectionUnavailable}</p>
      <Button type="button" onClick={() => setAttempt(n => n + 1)}>{copy.selectionRetry}</Button>
    </div> : committed && request ? <CampaignCustomerMultiSelect
      scope={scope} authorityKey={actor ?? "authenticated-session"} committed={committed} request={request}
      onChange={receipt => setCommitted({
        side: scope.side, criterionId: scope.criterionId, selectionSetId: receipt.selectionId,
        memberCount: receipt.selectedCount, campaignRevision: receipt.campaignRevision, setRevision: receipt.setRevision,
      })}
    /> : <p role="status">{copy.preparingSelection}</p>}
  </section>;
}
