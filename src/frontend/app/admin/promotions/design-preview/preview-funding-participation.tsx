"use client";

import { useMemo, useState } from "react";
import dayjs from "dayjs";
import { Badge, Button, Field, Input, MessageBox, Select } from "../../../../design-system";
import { JalaliDatePicker } from "../../../../design-system/app-data-grid/jalali-date-picker";
import type { useRegistryLocale } from "../../../../lib/i18n/locale-context.tsx";
import { promotionPreviewText } from "../../../../lib/i18n/promotion-preview-messages.ts";
import { type PreviewParticipationCandidate, type PreviewParticipationConsequence, type PreviewParticipationIssueCode, type PreviewSellerResponse } from "./preview-model-participation.ts";
import { useSellerDisplayNames } from "./preview-item-scope-resolution.ts";
import type { PreviewCampaign } from "./preview-model.ts";
import { PARTICIPATION_PAGE_SIZE, PARTICIPATION_ISSUE_KEYS, ROLE_KEYS, STATUS_KEYS, candidateLabel, statusTone } from "./preview-funding-labels.ts";
import type { Messages, CandidateStatus } from "./preview-funding-labels.ts";

/* ————————————————————— participation ————————————————————— */

export function ParticipationBlock({
  campaign, consequence, deadlineIssues, fingerprint, messages, culture, registry, jalali, fmt, onDeadline, onPatch,
}: {
  campaign: PreviewCampaign;
  consequence: PreviewParticipationConsequence;
  deadlineIssues: PreviewParticipationIssueCode[];
  fingerprint: string;
  messages: Messages;
  culture: string;
  registry: ReturnType<typeof useRegistryLocale>;
  jalali: boolean;
  fmt: Intl.NumberFormat;
  onDeadline: (iso: string) => void;
  onPatch: (patch: Partial<PreviewCampaign>) => void;
}) {
  const [search, setSearch] = useState("");
  const [statusFilter, setStatusFilter] = useState<CandidateStatus | "all">("all");
  const [page, setPage] = useState(1);
  const [simulate, setSimulate] = useState<PreviewParticipationCandidate | null>(null);

  const statusOf = (sellerId: string): CandidateStatus => {
    if (consequence.termsChanged.includes(sellerId)) return "changed";
    if (consequence.accepted.includes(sellerId)) return "accepted";
    if (consequence.declined.includes(sellerId)) return "declined";
    if (consequence.noResponse.includes(sellerId)) return "noResponse";
    return "pending";
  };

  const rows = useMemo(() => consequence.candidates.map((candidate) => ({
    candidate,
    status: statusOf(candidate.sellerId),
  })), [consequence]);

  const pageRowsAll = useMemo(() => {
    const query = search.trim().toLocaleLowerCase();
    return rows.filter((row) => {
      if (statusFilter !== "all" && row.status !== statusFilter) return false;
      if (!query) return true;
      const label = candidateLabel(row.candidate, {}, registry, messages);
      return label.toLocaleLowerCase().includes(query);
    });
  }, [rows, search, statusFilter, messages]);

  const pageCount = Math.max(1, Math.ceil(pageRowsAll.length / PARTICIPATION_PAGE_SIZE));
  const safePage = Math.min(page, pageCount);
  const pageRows = pageRowsAll.slice((safePage - 1) * PARTICIPATION_PAGE_SIZE, safePage * PARTICIPATION_PAGE_SIZE);
  const sellerNames = useSellerDisplayNames(pageRows.map((row) => row.candidate.sellerId), culture);

  const setResponse = (sellerId: string, response: PreviewSellerResponse) => {
    const previous = campaign.participation ?? {};
    const responses = { ...(previous.responses ?? {}) };
    if (response === "pending") delete responses[sellerId];
    else responses[sellerId] = response === "accepted" ? { response, acceptedTermsFingerprint: fingerprint } : { response };
    onPatch({ participation: { ...previous, responses } });
    setSimulate(null);
  };

  const counts = {
    accepted: consequence.accepted.length,
    pending: consequence.pending.length,
    declined: consequence.declined.length,
    noResponse: consequence.noResponse.length,
    changed: consequence.termsChanged.length,
  };
  const platformMode = consequence.mode === "platform";

  return (
    <div className="min-w-0 space-y-2 rounded-ds border border-border p-2" data-testid="promotion-preview-participation">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <div>
          <h2 className="text-lg font-black text-foreground">{messages.participationTitle}</h2>
          <p className="mt-1 max-w-3xl text-xs text-muted">{messages.participationIntro}</p>
        </div>
        <Badge tone={platformMode ? "info" : "neutral"}>
          {consequence.mode === "implicit-store" ? messages.participationModeImplicit : consequence.mode === "seller-owned" ? messages.participationModeSellerOwned : messages.participationModePlatform}
        </Badge>
      </div>

      {platformMode ? (
        <>
          <div className="grid gap-2 sm:grid-cols-[minmax(0,18rem)_minmax(0,1fr)] sm:items-end">
            <DeadlineField value={campaign.participation?.responseDeadline ?? ""} jalali={jalali} messages={messages} onChange={onDeadline} />
            <div className="flex flex-wrap items-center gap-2">
              <Badge tone="warning">{messages.participationSampleOnly}</Badge>
              <p className="text-[11px] text-muted">{messages.participationFixtureNote}</p>
            </div>
          </div>
          {deadlineIssues.length > 0 ? (
            <ul className="space-y-0.5" data-testid="participation-issues">
              {deadlineIssues.map((code) => <li key={code} className="text-xs text-danger">{messages[PARTICIPATION_ISSUE_KEYS[code]]}</li>)}
            </ul>
          ) : null}

          {consequence.candidatesPending ? <p className="text-[11px] text-warning" data-testid="participation-pending">{messages.participationPending}</p> : null}
          {consequence.candidateTotal !== undefined && consequence.candidateTotal > consequence.candidates.length ? (
            <p className="text-[11px] text-warning" data-testid="participation-truncated">
              {promotionPreviewText(messages.participationCandidatesTruncated, { shown: fmt.format(consequence.candidates.length), total: fmt.format(consequence.candidateTotal) })}
            </p>
          ) : null}

          <p className="text-[11px] text-muted tabular-nums" data-testid="participation-counts">
            {promotionPreviewText(messages.participationCountsLine, {
              accepted: fmt.format(counts.accepted),
              pending: fmt.format(counts.pending),
              declined: fmt.format(counts.declined),
              noResponse: fmt.format(counts.noResponse),
              changed: fmt.format(counts.changed),
            })}
          </p>
          <p className="text-[11px] text-muted" data-testid="participation-activation-summary">
            {consequence.excluded.length > 0
              ? promotionPreviewText(messages.participationActivationExcluded, { count: fmt.format(consequence.excluded.length) })
              : messages.participationActivationReady}
          </p>
          {consequence.issues.filter((issue) => !deadlineIssues.includes(issue)).length > 0 ? (
            <ul className="space-y-0.5" data-testid="participation-status-issues">
              {consequence.issues.filter((issue) => !deadlineIssues.includes(issue)).map((code) => (
                <li key={code} className="text-xs text-danger">{messages[PARTICIPATION_ISSUE_KEYS[code]]}</li>
              ))}
            </ul>
          ) : null}

          <div className="grid gap-1.5 sm:grid-cols-[minmax(0,16rem)_minmax(0,12rem)]" data-testid="participation-filters">
            <Field id="participation-search" label={messages.participationColName}>
              <Input value={search} data-testid="participation-search" placeholder={messages.participationSearchPlaceholder}
                onChange={(event) => { setSearch(event.target.value); setPage(1); }} />
            </Field>
            <Field id="participation-status-filter" label={messages.participationStatusFilter}>
              <Select value={statusFilter} data-testid="participation-status-filter"
                onChange={(event) => { setStatusFilter(event.target.value as CandidateStatus | "all"); setPage(1); }}>
                <option value="all">{messages.participationFilterAll}</option>
                {(Object.keys(STATUS_KEYS) as CandidateStatus[]).map((status) => (
                  <option key={status} value={status}>{messages[STATUS_KEYS[status]]}</option>
                ))}
              </Select>
            </Field>
          </div>

          <div className="min-w-0 overflow-x-auto">
            <table className="w-full min-w-[36rem] border-collapse text-[11px]">
              <thead>
                <tr className="text-muted">
                  <th className="px-1.5 py-1 text-start font-bold">{messages.participationColName}</th>
                  <th className="px-1.5 py-1 text-start font-bold">{messages.participationColRole}</th>
                  <th className="px-1.5 py-1 text-start font-bold">{messages.participationColStatus}</th>
                  <th className="px-1.5 py-1 text-start font-bold">{messages.participationColAction}</th>
                </tr>
              </thead>
              <tbody>
                {pageRows.map(({ candidate, status }) => (
                  <tr key={candidate.sellerId} className="border-t border-border align-top" data-testid={`participation-row-${candidate.sellerId}`}>
                    <td className="px-1.5 py-1.5 break-words font-bold text-foreground">
                      {candidateLabel(candidate, sellerNames, registry, messages)}
                    </td>
                    <td className="px-1.5 py-1.5 text-muted">
                      {candidate.roles.map((role) => messages[ROLE_KEYS[role]]).join(" · ")}
                    </td>
                    <td className="px-1.5 py-1.5"><Badge tone={statusTone(status)}>{messages[STATUS_KEYS[status]]}</Badge></td>
                    <td className="px-1.5 py-1.5">
                      <Button type="button" tone="secondary" className="min-h-8 px-2 text-[11px]"
                        data-testid={`participation-simulate-${candidate.sellerId}`} onClick={() => setSimulate(candidate)}>
                        {messages.participationSimulateAction}
                      </Button>
                    </td>
                  </tr>
                ))}
                {pageRows.length === 0 ? (
                  <tr><td colSpan={4} className="px-1.5 py-2 text-muted">{messages.participationNoCandidates}</td></tr>
                ) : null}
              </tbody>
            </table>
          </div>

          {pageRowsAll.length > PARTICIPATION_PAGE_SIZE ? (
            <div className="flex flex-wrap items-center justify-between gap-2 text-[11px]" data-testid="participation-pager">
              <span className="text-muted tabular-nums" data-testid="participation-page-status">
                {promotionPreviewText(messages.participationPageStatus, { page: fmt.format(safePage), pages: fmt.format(pageCount) })}
              </span>
              <div className="flex items-center gap-1.5">
                <Button type="button" tone="secondary" className="min-h-8 px-2 text-[11px]" disabled={safePage <= 1}
                  data-testid="participation-page-prev" onClick={() => setPage(Math.max(1, safePage - 1))}>{messages.participationPagePrev}</Button>
                <Button type="button" tone="secondary" className="min-h-8 px-2 text-[11px]" disabled={safePage >= pageCount}
                  data-testid="participation-page-next" onClick={() => setPage(Math.min(pageCount, safePage + 1))}>{messages.participationPageNext}</Button>
              </div>
            </div>
          ) : null}

          <MessageBox
            open={simulate !== null}
            title={messages.participationSimulateTitle}
            text={messages.participationSimulateNote}
            closeLabel={messages.participationClose}
            testId="participation-simulate-dialog"
            onClose={() => setSimulate(null)}
            actions={simulate ? (
              <>
                <Button type="button" tone="secondary" className="min-h-9 px-2 text-[11px]" data-testid="participation-simulate-pending"
                  onClick={() => setResponse(simulate.sellerId, "pending")}>{messages.participationResponsePending}</Button>
                <Button type="button" tone="ghost" className="min-h-9 px-2 text-[11px]" data-testid="participation-simulate-declined"
                  onClick={() => setResponse(simulate.sellerId, "declined")}>{messages.participationStatusRejected}</Button>
                <Button type="button" className="min-h-9 px-2 text-[11px]" data-testid="participation-simulate-accepted"
                  onClick={() => setResponse(simulate.sellerId, "accepted")}>{messages.participationStatusAccepted}</Button>
              </>
            ) : null}
          />
        </>
      ) : (
        <div className="space-y-1" data-testid="participation-implicit-status">
          <p className="text-xs text-muted">
            {consequence.mode === "seller-owned" ? messages.participationSellerOwnedStatus : messages.participationStoreStatus}
          </p>
          {consequence.mode === "seller-owned" && consequence.candidates[0] ? (
            <div className="flex flex-wrap items-center gap-2 text-[11px]">
              <Badge tone="success">{messages.participationStatusAccepted}</Badge>
              <span className="break-words text-muted">{candidateLabel(consequence.candidates[0], {}, registry, messages)}</span>
              <span className="text-muted">{consequence.candidates[0].roles.map((role) => messages[ROLE_KEYS[role]]).join(" · ")}</span>
            </div>
          ) : null}
        </div>
      )}
    </div>
  );
}

function DeadlineField({ value, jalali, messages, onChange }: {
  value: string;
  jalali: boolean;
  messages: Messages;
  onChange: (iso: string) => void;
}) {
  const date = dayjs(value);
  const valid = Boolean(value) && date.isValid();
  if (!jalali) {
    return (
      <Field id="participation-deadline" label={messages.participationDeadlineBeforeStart}>
        <Input type="datetime-local" dir="ltr" data-testid="participation-deadline"
          value={valid ? date.format("YYYY-MM-DDTHH:mm") : ""}
          onChange={(event) => {
            const next = dayjs(event.target.value);
            onChange(event.target.value && next.isValid() ? next.toISOString() : "");
          }} />
      </Field>
    );
  }
  return (
    <div className="min-w-0 space-y-1" data-testid="participation-deadline-fa">
      <span className="block text-sm font-medium">{messages.participationDeadlineBeforeStart}</span>
      <div className="grid min-w-0 grid-cols-[minmax(0,1fr)_minmax(0,6.5rem)] gap-2">
        <JalaliDatePicker value={valid ? value : undefined} locale="fa" ariaLabel={messages.participationDeadlineBeforeStart}
          onChange={(iso) => {
            if (!iso) { onChange(""); return; }
            const next = dayjs(iso).hour(valid ? date.hour() : 0).minute(valid ? date.minute() : 0).second(0).millisecond(0);
            onChange(next.isValid() ? next.toISOString() : "");
          }} />
        <Input type="time" dir="ltr" aria-label={`${messages.participationDeadlineBeforeStart} — HH:MM`} disabled={!valid}
          data-testid="participation-deadline-time"
          value={valid ? date.format("HH:mm") : ""}
          onChange={(event) => {
            const [hour, minute] = event.target.value.split(":").map(Number);
            if (valid && event.target.value && Number.isFinite(hour) && Number.isFinite(minute)) {
              onChange(date.hour(hour!).minute(minute!).second(0).millisecond(0).toISOString());
            }
          }} />
      </div>
    </div>
  );
}
