"use client";

import { useCallback, useMemo, useState } from "react";
import dayjs from "dayjs";
import { AppGridSelectionDialog, Badge, Button, Field, Input } from "../../../design-system";
import type { GridColumnDef, GridServerQuery } from "../../../design-system/data-grid/types";
import { JalaliDatePicker } from "../../../design-system/app-data-grid/jalali-date-picker";
import { useLocale, type useRegistryLocale } from "../../../lib/i18n/locale-context.tsx";
import { promotionPreviewText } from "../../../lib/i18n/promotion-preview-messages.ts";
import { promotionReferenceMessagesFor } from "../../../lib/i18n/messages.ts";
import { isItemScopeGuid } from "../index.ts";
import { resolveOwnerReferencePage, REFERENCE_PAGE_SIZE } from "./preview-owner-reference-api.ts";
import { operationalLane, usePromotionPartnerRuntime } from "./partner-runtime-context.tsx";
import type { PreviewParticipationCandidate, PreviewParticipationConsequence, PreviewParticipationIssueCode } from "./preview-model-participation.ts";
import type { PreviewCampaign } from "./preview-model.ts";
import { PARTICIPATION_PAGE_SIZE, PARTICIPATION_ISSUE_KEYS, ROLE_KEYS, STATUS_KEYS, candidateLabel, statusTone } from "./preview-funding-labels.ts";
import type { Messages, CandidateStatus } from "./preview-funding-labels.ts";
import { useApprovedCatalog } from "./catalog-context.tsx";
import { OperationalParticipationMonitor } from "./operational-participation-monitor.tsx";

type Registry = ReturnType<typeof useRegistryLocale>;
type SellerViewRow = { id: string; name: string; role: string; status: CandidateStatus | null };

/** Authoritative paged roster read for an enumerable live platform scope, supplied by the screen. */
export type ParticipationRosterQuery = (params: { search: string; page: number; pageSize: number }) => Promise<{
  rows: readonly { sellerId: string; displayName: string; roles: readonly string[] }[];
  total: number;
}>;

function statusOf(consequence: PreviewParticipationConsequence, sellerId: string): CandidateStatus {
  if (consequence.termsChanged.includes(sellerId)) return "changed";
  if (consequence.accepted.includes(sellerId)) return "accepted";
  if (consequence.declined.includes(sellerId)) return "declined";
  if (consequence.noResponse.includes(sellerId)) return "noResponse";
  return "pending";
}

function roleLabel(role: string, messages: Messages): string {
  const key = ROLE_KEYS[role as keyof typeof ROLE_KEYS];
  return key ? messages[key] : role;
}

/**
 * Read-only seller viewer over the exact distinct eligible population.
 * With an authoritative paged roster reader the viewer shows the full set with a real total and
 * server-side search beyond the first page. Without one, a truncated bounded snapshot is reported
 * as an actionable error rather than silently presented as the complete population.
 */
function ParticipationSellerDialog({ candidates, consequence, requestSent, rosterQuery, onClose, messages, registry, fmt }: {
  candidates: readonly PreviewParticipationCandidate[];
  consequence: PreviewParticipationConsequence;
  requestSent: boolean;
  rosterQuery?: ParticipationRosterQuery;
  onClose: () => void;
  messages: Messages;
  registry: Registry;
  fmt: Intl.NumberFormat;
}) {
  const locale = useLocale();
  const runtime = usePromotionPartnerRuntime();
  const catalog = useApprovedCatalog();
  const lane = operationalLane(runtime);
  const request = runtime.kind === "operational" ? runtime.request : catalog.operational ? null : undefined;
  const sellerId = runtime.kind === "operational" ? runtime.sellerId ?? undefined : undefined;
  const { culture, direction, languageId } = registry.locale;
  const ref = promotionReferenceMessagesFor(culture);
  const columns = useMemo<GridColumnDef<SellerViewRow>[]>(() => [
    { id: "name", header: messages.participationColName, accessor: row => row.name, width: 300, minWidth: 160, sortable: false, filterable: false, hideable: false, resizable: false, reorderable: false },
    { id: "role", header: messages.participationColRole, accessor: row => row.role, width: 170, minWidth: 100, sortable: false, filterable: false, hideable: false, resizable: false, reorderable: false },
    ...(requestSent ? [{ id: "status", header: messages.participationColStatus, accessor: (row: SellerViewRow) => row.status ? messages[STATUS_KEYS[row.status]] : "", cell: (row: SellerViewRow) => row.status ? <Badge tone={statusTone(row.status)}>{messages[STATUS_KEYS[row.status]]}</Badge> : null, width: 180, minWidth: 120, sortable: false, filterable: false, hideable: false, resizable: false, reorderable: false }] : []),
  ], [messages, requestSent]);
  const queryAdapter = useCallback(async (query: GridServerQuery) => {
    // Authoritative path: the owning module pages the exact distinct population and owns the total;
    // search is a server-side name predicate so it reaches sellers beyond the first page.
    if (rosterQuery) {
      const page = await rosterQuery({ search: (query.search ?? "").trim(), page: query.page, pageSize: query.pageSize });
      const rows: SellerViewRow[] = page.rows.map(row => ({
        id: row.sellerId,
        name: row.displayName?.trim() || messages.participationNameUnavailable,
        role: row.roles.map(role => roleLabel(role, messages)).join(" · "),
        status: requestSent ? statusOf(consequence, row.sellerId) : null,
      }));
      return { rows, total: page.total };
    }
    // A missing complete server roster is an actionable error, not a list of the first 20.
    const realIds = candidates.map(row => row.sellerId).filter(isItemScopeGuid);
    if (consequence.candidatesPending || (consequence.candidateTotal ?? candidates.length) > candidates.length || realIds.length > REFERENCE_PAGE_SIZE) {
      throw new Error(messages.participationRosterIncomplete);
    }
    if (request === null) throw new Error(messages.participationRosterNamesUnavailable);
    const refs = await resolveOwnerReferencePage("seller", realIds, culture, languageId, undefined, request, lane, sellerId);
    const names = Object.fromEntries(refs.map(row => [row.id, row.label]));
    // No repeated fictional "name unavailable" rows for a broken live reference directory.
    if (realIds.some(id => !names[id]?.trim())) throw new Error(messages.participationRosterNamesUnavailable);
    const term = (query.search ?? "").trim().toLocaleLowerCase(culture);
    const rows = candidates.map(candidate => ({
      id: candidate.sellerId,
      name: candidateLabel(candidate, names, registry, messages),
      role: candidate.roles.map(role => messages[ROLE_KEYS[role]]).join(" · "),
      status: requestSent ? statusOf(consequence, candidate.sellerId) : null,
    })).filter(row => !term || [row.name, row.role, row.status ? messages[STATUS_KEYS[row.status]] : ""].some(value => value.toLocaleLowerCase(culture).includes(term)));
    const start = Math.max(0, query.page - 1) * query.pageSize;
    return { rows: rows.slice(start, start + query.pageSize), total: rows.length };
  }, [candidates, consequence, culture, languageId, messages, registry, requestSent, rosterQuery, request, lane, sellerId]);
  return <AppGridSelectionDialog<SellerViewRow>
    open onClose={onClose} onConfirm={() => undefined}
    title={messages.participationViewSellers}
    columns={columns} queryAdapter={queryAdapter}
    locale={locale} direction={direction} culture={culture}
    gridId="promotion-participation-seller-view" testId="participation-seller-list"
    allLabel={ref.refAll} selectedLabel={ref.refSelected} confirmLabel={ref.refConfirm} cancelLabel={ref.refCancel}
    emptyLabel={messages.participationEmpty} rowNoun={{ fa: ref.refRowNoun, en: ref.refRowNoun }}
    pickerOptions={{ pageSize: PARTICIPATION_PAGE_SIZE, searchDebounceMs: 300 }}
    readOnly={{ closeLabel: messages.participationClose, countLabel: total => fmt.format(total) + " " + ref.refRowNoun }}
  />;
}

export function ParticipationBlock({
  campaign, consequence, deadlineIssues, fingerprint, rosterQuery, messages, culture, registry, jalali, fmt, onDeadline, onRetryScope, onNavigateItems, partnerOnly = false,
}: {
  campaign: PreviewCampaign;
  consequence: PreviewParticipationConsequence;
  deadlineIssues: PreviewParticipationIssueCode[];
  fingerprint: string;
  rosterQuery?: ParticipationRosterQuery;
  messages: Messages;
  culture: string;
  registry: Registry;
  jalali: boolean;
  fmt: Intl.NumberFormat;
  onDeadline: (iso: string) => void;
  onRetryScope?: () => void;
  onNavigateItems?: () => void;
  partnerOnly?: boolean;
}) {
  void culture;
  const catalog = useApprovedCatalog();
  const [showSellers, setShowSellers] = useState(false);
  const requestSent = !catalog.operational && Boolean(campaign.participation?.requestSentAt && campaign.participation.requestFingerprint && campaign.participation.requestFingerprint === fingerprint);
  // candidateTotal is the authoritative scope count for the single-rule selling roster. Only IDs
  // are sampled by the resolver; a truncated ID sample is not an unavailable roster.
  const eligibleCount = consequence.candidateTotal ?? consequence.candidates.length;
  const rosterAvailable = Boolean(rosterQuery) || !consequence.candidatesPending;
  const scopeReady = !consequence.scopeFailed && !consequence.scopeUnconfigured && !consequence.scopeLoading;
  const totals = [
    consequence.accepted.length > 0 ? promotionPreviewText(messages.participationTotalsAccepted, { count: fmt.format(consequence.accepted.length) }) : null,
    consequence.pending.length > 0 ? promotionPreviewText(messages.participationTotalsPending, { count: fmt.format(consequence.pending.length) }) : null,
    consequence.declined.length > 0 ? promotionPreviewText(messages.participationTotalsDeclined, { count: fmt.format(consequence.declined.length) }) : null,
    consequence.noResponse.length > 0 ? promotionPreviewText(messages.participationTotalsNoResponse, { count: fmt.format(consequence.noResponse.length) }) : null,
    consequence.termsChanged.length > 0 ? promotionPreviewText(messages.participationTotalsChanged, { count: fmt.format(consequence.termsChanged.length) }) : null,
  ].filter(Boolean);

  if (consequence.mode !== "platform") return null;
  if (catalog.operational && campaign.ownerSellerId == null && campaign.status !== "draft") {
    return <OperationalParticipationMonitor campaign={campaign} messages={messages} registry={registry} fmt={fmt} />;
  }
  return (
    <div className="min-w-0 space-y-2 rounded-ds border border-border p-2" data-testid="promotion-preview-participation">
      <h2 className="text-lg font-black text-foreground">{messages.participationTitle}</h2>
      {consequence.scopeUnconfigured ? (
        <div className="flex flex-wrap items-center gap-2" data-testid="participation-stage-scope-missing">
          <p className="text-xs text-muted">{messages.participationStageScopeMissing}</p>
          {onNavigateItems ? <Button type="button" tone="secondary" className="min-h-8 px-2 text-[11px]" data-testid="participation-go-items" onClick={onNavigateItems}>{messages.participationGoToItems}</Button> : null}
        </div>
      ) : consequence.scopeFailed ? (
        <div className="flex flex-wrap items-center gap-2" data-testid="participation-load-failed">
          <p className="text-xs text-danger">{messages.participationLoadFailed}</p>
          {onRetryScope ? <Button type="button" tone="secondary" className="min-h-8 px-2 text-[11px]" data-testid="participation-retry" onClick={onRetryScope}>{messages.participationRetry}</Button> : null}
        </div>
      ) : !scopeReady ? <p className="text-xs text-muted" data-testid="participation-loading">{messages.participationLoading}</p>
        : eligibleCount === 0 ? <p className="text-xs text-muted" data-testid="participation-empty">{messages.participationEmpty}</p> : (
        <>
          <div className="flex flex-wrap items-center justify-between gap-2">
            <p className="text-xs font-bold text-foreground tabular-nums" data-testid="participation-eligible-count">
              {!rosterAvailable ? messages.participationRosterIncomplete : promotionPreviewText(messages.participationEligibleCount, { count: fmt.format(eligibleCount) })}
            </p>
            <Button type="button" tone="secondary" className="min-h-8 px-2 text-xs" data-testid="participation-view-sellers" onClick={() => setShowSellers(true)}>
              {messages.participationViewSellers}
            </Button>
          </div>
          <p className="text-xs text-muted">{partnerOnly ? messages.participationPartnerConsent : messages.participationConsentSentence}</p>
          <div className="grid gap-2 sm:grid-cols-[minmax(0,18rem)_minmax(0,1fr)] sm:items-end">
            <DeadlineField value={campaign.participation?.responseDeadline ?? ""} jalali={jalali} messages={messages} onChange={onDeadline} />
            {deadlineIssues.length > 0 && (campaign.participation?.responseDeadline ?? "").trim() ? (
              <ul className="space-y-0.5" data-testid="participation-issues">
                {deadlineIssues.map(code => <li key={code} className="text-xs text-danger">{messages[PARTICIPATION_ISSUE_KEYS[code]]}</li>)}
              </ul>
            ) : null}
          </div>
          {!requestSent || consequence.candidatesPending ? <p className="text-xs text-muted" data-testid="participation-auto-after-approval">{messages.participationAutoAfterApproval}</p> : (
            <div className="space-y-1" data-testid="participation-monitoring">
              <p className="text-xs font-bold text-foreground">{messages.participationMonitoringTitle}</p>
              <p className="text-xs text-muted tabular-nums" data-testid="participation-totals">{totals.join(" · ")}</p>
              {!consequence.candidatesPending && consequence.pending.length === 0 && consequence.accepted.length === 0 ? <p className="text-xs text-danger">{messages.participationIssueNoAccepted}</p> : null}
            </div>
          )}
          {showSellers ? <ParticipationSellerDialog candidates={consequence.candidates} consequence={consequence} requestSent={requestSent && !consequence.candidatesPending} rosterQuery={rosterQuery} onClose={() => setShowSellers(false)} messages={messages} registry={registry} fmt={fmt} /> : null}
        </>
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
