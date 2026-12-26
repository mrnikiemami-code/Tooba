"use client";

import { useEffect, useState } from "react";
import { Button } from "../../../design-system";
import type { useRegistryLocale } from "../../../lib/i18n/locale-context.tsx";
import { promotionPreviewText } from "../../../lib/i18n/promotion-preview-messages.ts";
import { readCampaignParticipationSummary, type CampaignParticipationRequest, type CampaignParticipationSummary } from "../api/campaign-participation-api.ts";
import { usePromotionPartnerRuntime } from "./partner-runtime-context.tsx";
import type { PreviewCampaign } from "./preview-model-campaign.ts";
import type { Messages } from "./preview-funding-labels.ts";
import { OperationalParticipationRoster } from "./operational-participation-roster.tsx";

type Registry = ReturnType<typeof useRegistryLocale>;
type Outcome = { kind: "ready"; summary: CampaignParticipationSummary } | { kind: "error" };
type Load = {
  request: CampaignParticipationRequest;
  campaignId: string;
  version: number;
  refresh: number;
  outcome: Outcome;
};

/** Monitoring for a persisted platform campaign; never substitute current draft scope for frozen recipients. */
export function OperationalParticipationMonitor({ campaign, messages, registry, fmt }: {
  campaign: Pick<PreviewCampaign, "id" | "version">;
  messages: Messages;
  registry: Registry;
  fmt: Intl.NumberFormat;
}) {
  const runtime = usePromotionPartnerRuntime();
  const request = runtime.kind === "operational" ? runtime.request : null;
  const [refresh, setRefresh] = useState(0);
  const [loaded, setLoaded] = useState<Load | null>(null);
  const [opened, setOpened] = useState<{ request: CampaignParticipationRequest; campaignId: string; version: number; revision: number } | null>(null);
  const { id: campaignId, version } = campaign;

  useEffect(() => {
    if (!request) return;
    let active = true;
    const cancellation = new AbortController();
    const publish = (outcome: Outcome) => {
      if (active) setLoaded({ request, campaignId, version, refresh, outcome });
    };
    void readCampaignParticipationSummary({ campaignId, owner: { kind: "platform" } }, request, cancellation.signal)
      .then(summary => publish({ kind: "ready", summary }))
      .catch(() => publish({ kind: "error" }));
    return () => { active = false; cancellation.abort(); };
  }, [request, campaignId, version, refresh]);

  // Scope/actor/refresh changes clear stale data during render, before the next effect starts.
  const current = loaded && loaded.request === request && loaded.campaignId === campaignId
    && loaded.version === version && loaded.refresh === refresh ? loaded.outcome : null;
  const unavailable = !request || current?.kind === "error";
  const summary = current?.kind === "ready" ? current.summary : null;
  const roster = opened && opened.request === request && opened.campaignId === campaignId && opened.version === version
    && (!summary || summary.confirmedRevision === opened.revision) && !unavailable ? opened : null;
  useEffect(() => {
    setOpened(previous => previous && (previous.request !== request || previous.campaignId !== campaignId
      || previous.version !== version || current?.kind === "error"
      || (summary && summary.confirmedRevision !== previous.revision)) ? null : previous);
  }, [request, campaignId, version, current?.kind, summary?.confirmedRevision]);
  const reload = () => setRefresh(value => value + 1);
  const totals = summary ? [
    [summary.accepted, messages.participationTotalsAccepted],
    [summary.pending, messages.participationTotalsPending],
    [summary.declined, messages.participationTotalsDeclined],
    [summary.expired, messages.participationTotalsNoResponse],
    [summary.excluded, messages.participationTotalsExcluded],
  ] as const : [];
  const deadline = summary?.responseDeadline
    ? new Intl.DateTimeFormat(registry.locale.culture, {
      dateStyle: "medium", timeStyle: "short",
      calendar: registry.locale.calendar === "jalali" ? "persian" : "gregory",
    }).format(new Date(summary.responseDeadline)) : null;

  return <div className="min-w-0 space-y-2 rounded-ds border border-border p-2" data-testid="promotion-operational-participation">
    <div className="flex flex-wrap items-center justify-between gap-2">
      <h2 className="text-lg font-black text-foreground">{messages.participationTitle}</h2>
      {request && current ? <Button type="button" tone="secondary" onClick={reload}
        className="min-h-8 px-2 text-xs">{unavailable ? messages.participationRetry : messages.participationRefresh}</Button> : null}
    </div>
    {unavailable ? <p role="alert" className="text-xs text-danger">{messages.participationLoadFailed}</p>
      : !summary ? <p role="status" className="text-xs text-muted">{messages.participationLoading}</p>
      : <>
        {summary.confirmedRevision === null ? <p role="alert" className="text-xs text-danger">{messages.participationCurrentRevisionUnavailable}</p> : <>
          <div className="flex flex-wrap items-center justify-between gap-2">
            <p className="text-xs font-bold text-foreground tabular-nums" data-testid="participation-eligible-count">
              {promotionPreviewText(messages.participationConfirmedRecipients, { count: fmt.format(summary.totalRecipients) })}
            </p>
            <Button type="button" tone="secondary" className="min-h-8 px-2 text-xs" disabled={!request}
              data-testid="participation-view-sellers" onClick={() => { if (summary.confirmedRevision !== null) setOpened({ request, campaignId, version, revision: summary.confirmedRevision }); }}>
              {messages.participationViewSellers}</Button>
          </div>
          {deadline && <p className="text-xs text-muted">{messages.participationDeadline}: <span className="font-medium text-foreground">{deadline}</span></p>}
          <div className="space-y-1" data-testid="participation-monitoring">
            <p className="text-xs font-bold text-foreground">{messages.participationMonitoringTitle}</p>
            <p className="text-xs text-muted tabular-nums" data-testid="participation-totals">{totals.map(([value, template]) =>
              promotionPreviewText(template, { count: fmt.format(value) })).join(" · ")}</p>
            {(summary.pendingGiftReplacements > 0 || summary.approvedGiftReplacements > 0) && <p className="text-xs text-muted tabular-nums" data-testid="participation-gift-totals">
              {promotionPreviewText(messages.participationTotalsGiftPending, { count: fmt.format(summary.pendingGiftReplacements) })}
              {" · "}
              {promotionPreviewText(messages.participationTotalsGiftApproved, { count: fmt.format(summary.approvedGiftReplacements) })}
            </p>}
            {summary.pending === 0 && summary.accepted === 0 && <p className="text-xs text-danger">{messages.participationIssueNoAccepted}</p>}
          </div>
        </>}
        {summary.superseded > 0 && <p className="text-xs text-muted tabular-nums">
          {promotionPreviewText(messages.participationTotalsSupersededHistory, { count: fmt.format(summary.superseded) })}
        </p>}
      </>}
    {roster ? <OperationalParticipationRoster key={campaignId + ":" + version + ":" + roster.revision}
      request={roster.request} campaignId={campaignId} revision={roster.revision} messages={messages}
      registry={registry} fmt={fmt} canMutate={summary?.confirmedRevision === roster.revision}
      onClose={() => setOpened(null)} onChanged={reload} /> : null}
  </div>;
}
