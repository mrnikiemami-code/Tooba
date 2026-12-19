"use client";

import { useMemo, useState } from "react";
import dayjs from "dayjs";
import { Badge, Button, Field, Input, Select } from "../../../../design-system";
import { JalaliDatePicker } from "../../../../design-system/app-data-grid/jalali-date-picker";
import type { useRegistryLocale } from "../../../../lib/i18n/locale-context.tsx";
import { promotionPreviewText } from "../../../../lib/i18n/promotion-preview-messages.ts";
import {
  type PreviewParticipationCandidate, type PreviewParticipationConsequence,
  type PreviewParticipationIssueCode, type PreviewParticipationRole,
} from "./preview-model-participation.ts";
import { useSellerDisplayNames } from "./preview-item-scope-resolution.ts";
import type { PreviewCampaign } from "./preview-model.ts";
import { PARTICIPATION_PAGE_SIZE, PARTICIPATION_ISSUE_KEYS, ROLE_KEYS, STATUS_KEYS, candidateLabel, statusTone } from "./preview-funding-labels.ts";
import type { Messages, CandidateStatus } from "./preview-funding-labels.ts";

/**
 * Stage-aware seller participation.
 *  Stage 1 (draft, scope not configured): one definition-gap sentence + optional Items nav.
 *  Stage 2 (draft, scope ready): eligible count + deadline + consent sentence + optional read-only list.
 *  Stage 3 (send): ONE simulated "review & send to all relevant sellers" action (local marker only).
 *  Stage 4 (monitoring, after requestSentAt): useful totals + one paged table.
 * Simulating an individual seller's response is NOT here — it lives in the Simulator scenario area,
 * because the business form must never let an operator answer on a seller's behalf.
 */
export function ParticipationBlock({
  campaign, consequence, deadlineIssues, messages, culture, registry, jalali, fmt, onDeadline, onPatch, onRetryScope, onNavigateItems,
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
  onRetryScope?: () => void;
  onNavigateItems?: () => void;
}) {
  const [showSellers, setShowSellers] = useState(false);
  const [search, setSearch] = useState("");
  const [statusFilter, setStatusFilter] = useState<CandidateStatus | "all">("all");
  const [page, setPage] = useState(1);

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

  const requestSent = Boolean(campaign.participation?.requestSentAt);
  const eligibleCount = consequence.candidateTotal ?? consequence.candidates.length;
  const scopeReady = !consequence.scopeFailed && !consequence.scopeUnconfigured && !consequence.scopeLoading;
  const showStage1 = consequence.scopeUnconfigured;
  const showLoading = consequence.scopeLoading && !scopeReady;
  const showFailed = consequence.scopeFailed;
  const showEmpty = scopeReady && eligibleCount === 0;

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

  const counts = {
    accepted: consequence.accepted.length,
    pending: consequence.pending.length,
    declined: consequence.declined.length,
    noResponse: consequence.noResponse.length,
    changed: consequence.termsChanged.length,
  };
  const sellerShareApplicable = consequence.mode === "platform";
  const sendRequest = () => onPatch({ participation: { ...(campaign.participation ?? {}), requestSentAt: new Date().toISOString() } });

  return (
    <div className="min-w-0 space-y-2 rounded-ds border border-border p-2" data-testid="promotion-preview-participation">
      <div>
        <h2 className="text-lg font-black text-foreground">{messages.participationTitle}</h2>
      </div>

      {consequence.mode !== "platform" ? (
        <div className="space-y-1" data-testid="participation-implicit-status">
          <p className="text-xs text-muted">
            {consequence.mode === "seller-owned" ? messages.participationSellerOwnedStatus : messages.participationStoreStatus}
          </p>
          {consequence.mode === "seller-owned" && consequence.candidates[0] ? (
            <div className="flex flex-wrap items-center gap-2 text-[11px]">
              <Badge tone="success">{messages.participationStatusAccepted}</Badge>
              <span className="break-words text-muted">{candidateLabel(consequence.candidates[0], {}, registry, messages)}</span>
            </div>
          ) : null}
        </div>
      ) : showStage1 ? (
        <div className="flex flex-wrap items-center gap-2" data-testid="participation-stage-scope-missing">
          <p className="text-xs text-muted">{messages.participationStageScopeMissing}</p>
          {onNavigateItems ? (
            <Button type="button" tone="secondary" className="min-h-8 px-2 text-[11px]" data-testid="participation-go-items" onClick={onNavigateItems}>
              {messages.participationGoToItems}
            </Button>
          ) : null}
        </div>
      ) : showFailed ? (
        <div className="flex flex-wrap items-center gap-2" data-testid="participation-load-failed">
          <p className="text-xs text-danger">{messages.participationLoadFailed}</p>
          {onRetryScope ? (
            <Button type="button" tone="secondary" className="min-h-8 px-2 text-[11px]" data-testid="participation-retry" onClick={onRetryScope}>
              {messages.participationRetry}
            </Button>
          ) : null}
        </div>
      ) : showLoading ? (
        <p className="text-xs text-muted" data-testid="participation-loading">{messages.participationLoading}</p>
      ) : showEmpty ? (
        <p className="text-xs text-muted" data-testid="participation-empty">{messages.participationEmpty}</p>
      ) : (
        <>
          {/* Stage 2: eligible count + consent + deadline (deadline errors only once the reviewer set one) */}
          <div className="flex flex-wrap items-center justify-between gap-2">
            <p className="text-xs font-bold text-foreground tabular-nums" data-testid="participation-eligible-count">
              {promotionPreviewText(messages.participationEligibleCount, { count: fmt.format(eligibleCount) })}
            </p>
            <Button type="button" tone="ghost" className="min-h-8 px-2 text-[11px]" data-testid="participation-view-sellers" onClick={() => setShowSellers((value) => !value)}>
              {showSellers ? messages.participationHideSellers : messages.participationViewSellers}
            </Button>
          </div>
          <p className="text-[11px] text-muted">{messages.participationConsentSentence}</p>

          <div className="grid gap-2 sm:grid-cols-[minmax(0,18rem)_minmax(0,1fr)] sm:items-end">
            <DeadlineField value={campaign.participation?.responseDeadline ?? ""} jalali={jalali} messages={messages} onChange={onDeadline} />
            {deadlineIssues.length > 0 && (campaign.participation?.responseDeadline ?? "").trim() ? (
              <ul className="space-y-0.5" data-testid="participation-issues">
                {deadlineIssues.map((code) => <li key={code} className="text-xs text-danger">{messages[PARTICIPATION_ISSUE_KEYS[code]]}</li>)}
              </ul>
            ) : null}
          </div>

          {/* Optional read-only paginated seller selector (no raw ids, no response/consent controls). */}
          {showSellers ? (
            <ReadOnlySellerList
              rows={rows}
              pageRows={pageRows}
              pageRowsAll={pageRowsAll}
              sellerNames={sellerNames}
              search={search}
              statusFilter={statusFilter}
              page={safePage}
              pageCount={pageCount}
              messages={messages}
              fmt={fmt}
              registry={registry}
              onSearch={(value) => { setSearch(value); setPage(1); }}
              onStatusFilter={(value) => { setStatusFilter(value); setPage(1); }}
              onPage={setPage}
            />
          ) : null}

          {/* Stage 3 → simple review state (no seller-owned response controls). */}
          {!requestSent ? (
            <div className="space-y-1" data-testid="participation-send">
              <Button type="button" className="min-h-9 px-3 text-xs" data-testid="participation-send-action" disabled={deadlineIssues.length > 0} onClick={sendRequest}>
                {messages.participationSendAction}
              </Button>
              {!((campaign.participation?.responseDeadline ?? "").trim()) ? (
                <p className="text-[11px] text-warning" data-testid="participation-deadline-hint">{messages.participationDeadlineMissing}</p>
              ) : null}
              <p className="text-[11px] text-muted">{messages.participationSendNote}</p>
            </div>
          ) : (
            <MonitoringBlock consequence={consequence} counts={counts} pageRows={pageRows} pageRowsAll={pageRowsAll} sellerNames={sellerNames}
              search={search} statusFilter={statusFilter} page={safePage} pageCount={pageCount} sellerShareApplicable={sellerShareApplicable}
              messages={messages} fmt={fmt} registry={registry}
              onSearch={(value) => { setSearch(value); setPage(1); }}
              onStatusFilter={(value) => { setStatusFilter(value); setPage(1); }}
              onPage={setPage} />
          )}
        </>
      )}
    </div>
  );
}

function MonitoringBlock({
  consequence, counts, pageRows, pageRowsAll, sellerNames, search, statusFilter, page, pageCount, sellerShareApplicable, messages, fmt, registry, onSearch, onStatusFilter, onPage,
}: {
  consequence: PreviewParticipationConsequence;
  counts: { accepted: number; pending: number; declined: number; noResponse: number; changed: number };
  pageRows: Array<{ candidate: PreviewParticipationCandidate; status: CandidateStatus }>;
  pageRowsAll: Array<{ candidate: PreviewParticipationCandidate; status: CandidateStatus }>;
  sellerNames: Record<string, string>;
  search: string;
  statusFilter: CandidateStatus | "all";
  page: number;
  pageCount: number;
  sellerShareApplicable: boolean;
  messages: Messages;
  fmt: Intl.NumberFormat;
  registry: ReturnType<typeof useRegistryLocale>;
  onSearch: (value: string) => void;
  onStatusFilter: (value: CandidateStatus | "all") => void;
  onPage: (page: number) => void;
}) {
  const totals = [
    counts.accepted > 0 ? promotionPreviewText(messages.participationTotalsAccepted, { count: fmt.format(counts.accepted) }) : null,
    counts.pending > 0 ? promotionPreviewText(messages.participationTotalsPending, { count: fmt.format(counts.pending) }) : null,
    counts.declined > 0 ? promotionPreviewText(messages.participationTotalsDeclined, { count: fmt.format(counts.declined) }) : null,
    counts.noResponse > 0 ? promotionPreviewText(messages.participationTotalsNoResponse, { count: fmt.format(counts.noResponse) }) : null,
    counts.changed > 0 ? promotionPreviewText(messages.participationTotalsChanged, { count: fmt.format(counts.changed) }) : null,
  ].filter(Boolean) as string[];
  return (
    <div className="space-y-2" data-testid="participation-monitoring">
      <p className="text-xs font-bold text-foreground">{messages.participationMonitoringTitle}</p>
      <p className="text-[11px] text-muted tabular-nums" data-testid="participation-totals">{totals.join(" · ")}</p>
      {consequence.issues.length > 0 ? (
        <ul className="space-y-0.5" data-testid="participation-status-issues">
          {consequence.issues.map((code) => <li key={code} className="text-xs text-danger">{messages[PARTICIPATION_ISSUE_KEYS[code]]}</li>)}
        </ul>
      ) : null}
      <div className="grid gap-1.5 sm:grid-cols-[minmax(0,16rem)_minmax(0,12rem)]" data-testid="participation-filters">
        <Field id="participation-search" label={messages.participationColName}>
          <Input value={search} data-testid="participation-search" placeholder={messages.participationSearchPlaceholder}
            onChange={(event) => onSearch(event.target.value)} />
        </Field>
        <Field id="participation-status-filter" label={messages.participationStatusFilter}>
          <Select value={statusFilter} data-testid="participation-status-filter"
            onChange={(event) => onStatusFilter(event.target.value as CandidateStatus | "all")}>
            <option value="all">{messages.participationFilterAll}</option>
            {(Object.keys(STATUS_KEYS) as CandidateStatus[]).map((status) => (
              <option key={status} value={status}>{messages[STATUS_KEYS[status]]}</option>
            ))}
          </Select>
        </Field>
      </div>
      <div className="min-w-0 overflow-x-auto">
        <table className="w-full min-w-[32rem] border-collapse text-[11px]">
          <thead>
            <tr className="text-muted">
              <th className="px-1.5 py-1 text-start font-bold">{messages.participationColName}</th>
              {sellerShareApplicable ? <th className="px-1.5 py-1 text-start font-bold">{messages.participationColSellerShare}</th> : null}
              <th className="px-1.5 py-1 text-start font-bold">{messages.participationColStatus}</th>
            </tr>
          </thead>
          <tbody>
            {pageRows.map(({ candidate, status }) => (
              <tr key={candidate.sellerId} className="border-t border-border align-top" data-testid={`participation-row-${candidate.sellerId}`}>
                <td className="px-1.5 py-1.5 break-words font-bold text-foreground">{candidateLabel(candidate, sellerNames, registry, messages)}</td>
                {sellerShareApplicable ? <td className="px-1.5 py-1.5 text-muted">{roleText(candidate.roles, messages)}</td> : null}
                <td className="px-1.5 py-1.5"><Badge tone={statusTone(status)}>{messages[STATUS_KEYS[status]]}</Badge></td>
              </tr>
            ))}
            {pageRows.length === 0 ? (
              <tr><td colSpan={sellerShareApplicable ? 3 : 2} className="px-1.5 py-2 text-muted">{messages.participationNoCandidates}</td></tr>
            ) : null}
          </tbody>
        </table>
      </div>
      <Pager page={page} pageCount={pageCount} messages={messages} fmt={fmt} onPage={onPage} />
    </div>
  );
}

function ReadOnlySellerList({
  rows, pageRows, pageRowsAll, sellerNames, search, statusFilter, page, pageCount, messages, fmt, registry, onSearch, onStatusFilter, onPage,
}: {
  rows: Array<{ candidate: PreviewParticipationCandidate; status: CandidateStatus }>;
  pageRows: Array<{ candidate: PreviewParticipationCandidate; status: CandidateStatus }>;
  pageRowsAll: Array<{ candidate: PreviewParticipationCandidate; status: CandidateStatus }>;
  sellerNames: Record<string, string>;
  search: string;
  statusFilter: CandidateStatus | "all";
  page: number;
  pageCount: number;
  messages: Messages;
  fmt: Intl.NumberFormat;
  registry: ReturnType<typeof useRegistryLocale>;
  onSearch: (value: string) => void;
  onStatusFilter: (value: CandidateStatus | "all") => void;
  onPage: (page: number) => void;
}) {
  void rows;
  return (
    <div className="space-y-1.5" data-testid="participation-seller-list">
      <div className="grid gap-1.5 sm:grid-cols-[minmax(0,16rem)_minmax(0,12rem)]">
        <Field id="participation-search" label={messages.participationColName}>
          <Input value={search} data-testid="participation-search" placeholder={messages.participationSearchPlaceholder}
            onChange={(event) => onSearch(event.target.value)} />
        </Field>
        <Field id="participation-status-filter" label={messages.participationStatusFilter}>
          <Select value={statusFilter} data-testid="participation-status-filter"
            onChange={(event) => onStatusFilter(event.target.value as CandidateStatus | "all")}>
            <option value="all">{messages.participationFilterAll}</option>
            {(Object.keys(STATUS_KEYS) as CandidateStatus[]).map((status) => (
              <option key={status} value={status}>{messages[STATUS_KEYS[status]]}</option>
            ))}
          </Select>
        </Field>
      </div>
      <div className="min-w-0 overflow-x-auto">
        <table className="w-full min-w-[28rem] border-collapse text-[11px]">
          <thead>
            <tr className="text-muted">
              <th className="px-1.5 py-1 text-start font-bold">{messages.participationColName}</th>
              <th className="px-1.5 py-1 text-start font-bold">{messages.participationColRole}</th>
              <th className="px-1.5 py-1 text-start font-bold">{messages.participationColStatus}</th>
            </tr>
          </thead>
          <tbody>
            {pageRows.map(({ candidate, status }) => (
              <tr key={candidate.sellerId} className="border-t border-border align-top" data-testid={`participation-row-${candidate.sellerId}`}>
                <td className="px-1.5 py-1.5 break-words font-bold text-foreground">{candidateLabel(candidate, sellerNames, registry, messages)}</td>
                <td className="px-1.5 py-1.5 text-muted">{roleText(candidate.roles, messages)}</td>
                <td className="px-1.5 py-1.5"><Badge tone={statusTone(status)}>{messages[STATUS_KEYS[status]]}</Badge></td>
              </tr>
            ))}
            {pageRows.length === 0 ? (
              <tr><td colSpan={3} className="px-1.5 py-2 text-muted">{messages.participationNoCandidates}</td></tr>
            ) : null}
          </tbody>
        </table>
      </div>
      <Pager page={page} pageCount={pageCount} messages={messages} fmt={fmt} onPage={onPage} />
    </div>
  );
}

function Pager({ page, pageCount, messages, fmt, onPage }: {
  page: number;
  pageCount: number;
  messages: Messages;
  fmt: Intl.NumberFormat;
  onPage: (page: number) => void;
}) {
  if (pageCount <= 1) return null;
  return (
    <div className="flex flex-wrap items-center justify-between gap-2 text-[11px]" data-testid="participation-pager">
      <span className="text-muted tabular-nums" data-testid="participation-page-status">
        {promotionPreviewText(messages.participationPageStatus, { page: fmt.format(page), pages: fmt.format(pageCount) })}
      </span>
      <div className="flex items-center gap-1.5">
        <Button type="button" tone="secondary" className="min-h-8 px-2 text-[11px]" disabled={page <= 1}
          data-testid="participation-page-prev" onClick={() => onPage(Math.max(1, page - 1))}>{messages.participationPagePrev}</Button>
        <Button type="button" tone="secondary" className="min-h-8 px-2 text-[11px]" disabled={page >= pageCount}
          data-testid="participation-page-next" onClick={() => onPage(Math.min(pageCount, page + 1))}>{messages.participationPageNext}</Button>
      </div>
    </div>
  );
}

function roleText(roles: PreviewParticipationRole[], messages: Messages): string {
  return roles.map((role) => messages[ROLE_KEYS[role]]).join(" · ");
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
      <Field id="participation-deadline" label={messages.participationDeadline}>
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
      <span className="block text-sm font-medium">{messages.participationDeadline}</span>
      <div className="grid min-w-0 grid-cols-[minmax(0,1fr)_minmax(0,6.5rem)] gap-2">
        <JalaliDatePicker value={valid ? value : undefined} locale="fa" ariaLabel={messages.participationDeadline}
          onChange={(iso) => {
            if (!iso) { onChange(""); return; }
            const next = dayjs(iso).hour(valid ? date.hour() : 0).minute(valid ? date.minute() : 0).second(0).millisecond(0);
            onChange(next.isValid() ? next.toISOString() : "");
          }} />
        <Input type="time" dir="ltr" aria-label={`${messages.participationDeadline} — HH:MM`} disabled={!valid}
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
