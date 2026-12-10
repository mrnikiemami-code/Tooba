"use client";

import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import {
  AppGridSelectionDialog, Button, ErrorState, Input,
  type AppGridServerSelectionCommit,
} from "../../../design-system";
import type { GridColumnDef } from "../../../design-system/data-grid";
import { useLocale, useRegistryLocale } from "../../../lib/i18n/locale-context";
import { customerAudienceMessagesFor, customerAudienceText, type CustomerAudienceMessages } from "../../../lib/i18n/customer-audience-messages.ts";
import {
  AudienceApiError, createAudienceApi, type AudienceAssignmentPage, type AudienceKind, type AudienceMemberPage,
  type AudienceOwner, type AudienceReferenceRow,
} from "../api/audience-api.ts";
import { createAudienceBulkApi, type BulkReceipt } from "../api/audience-bulk-api.ts";
import { createAudienceCandidateApi } from "../api/audience-candidate-api.ts";
import { createAudiencePopulation, type AudienceCustomerRow } from "../api/audience-population.ts";
import { AUDIENCE_EXPLICIT_LIMIT, createAudienceAssignmentAdapter } from "../api/audience-assignment-adapter.ts";

const PAGE_SIZE = 20;

function failureText(error: unknown, m: CustomerAudienceMessages): string {
  if (!(error instanceof AudienceApiError)) return m.unavailable;
  if (error.status === 401 || error.status === 403) return m.denied;
  if (error.code === "customer-audience.retired") return m.retiredConflict;
  if (error.code === "customer-audience.conflict") return m.conflict;
  if (error.code === "customer-audience.language_invalid") return m.languageInvalid;
  if (error.status === 0 || error.status >= 500) return m.unavailable;
  return m.saveFailed;
}

type MutableAction = "SetLevel" | "ClearLevel" | "AddGroup" | "RemoveGroup";

/** Reference-centric members, per-customer history and the shared selection dialog over the owner assignment contract. */
export function CustomerAudienceMembersPanel({ owner, reference, canAssign, onChanged }: {
  owner: AudienceOwner;
  reference: AudienceReferenceRow;
  canAssign: boolean;
  onChanged: (total: number) => void;
}) {
  const locale = useLocale();
  const registry = useRegistryLocale();
  const m = customerAudienceMessagesFor(registry.locale.language);
  const api = useMemo(() => createAudienceApi(owner), [owner]);
  const bulk = useMemo(() => createAudienceBulkApi(owner), [owner]);
  const population = useMemo(() => createAudiencePopulation({
    candidates: createAudienceCandidateApi(owner),
    assignments: id => api.assignments(id, true, 1),
  }), [owner, api]);
  const [members, setMembers] = useState<AudienceMemberPage | null>(null);
  const [page, setPage] = useState(1);
  const [search, setSearch] = useState("");
  const [failure, setFailure] = useState("");
  const [loading, setLoading] = useState(true);

  const [historyCustomer, setHistoryCustomer] = useState<AudienceMemberPage["rows"][number] | null>(null);
  const [history, setHistory] = useState<AudienceAssignmentPage | null>(null);
  const [historyPage, setHistoryPage] = useState(1);
  const [historyOpen, setHistoryOpen] = useState(false);
  const [historyError, setHistoryError] = useState("");

  const [action, setAction] = useState<MutableAction>(kindAction(reference.kind));
  const [dialogOpen, setDialogOpen] = useState(false);
  const [sessionKey, setSessionKey] = useState(0);
  const [receipt, setReceipt] = useState<number | null>(null);
  const [bulkReceipt, setBulkReceipt] = useState<BulkReceipt | null>(null);
  const [assignmentError, setAssignmentError] = useState("");
  const [reloadToken, setReloadToken] = useState(0);

  const memberGeneration = useRef(0);
  const historyGeneration = useRef(0);
  useEffect(() => () => { memberGeneration.current++; historyGeneration.current++; }, []);
  const loadMembers = useCallback(async (targetPage: number, targetSearch: string) => {
    const generation = ++memberGeneration.current;
    setLoading(true); setFailure("");
    try {
      const result = await api.members(reference.kind, reference.id, targetPage, targetSearch);
      if (generation !== memberGeneration.current) return;
      setMembers(result); setPage(result.page);
    } catch (caught) { if (generation === memberGeneration.current) { setMembers(null); setFailure(failureText(caught, m)); } }
    finally { if (generation === memberGeneration.current) setLoading(false); }
  }, [api, reference.kind, reference.id, m]);
  useEffect(() => { void loadMembers(1, ""); }, [loadMembers]);
  useEffect(() => { if (reloadToken > 0) void loadMembers(page, search); }, [reloadToken]); // eslint-disable-line react-hooks/exhaustive-deps

  const loadHistory = useCallback(async (customer: AudienceMemberPage["rows"][number], targetPage: number) => {
    const generation = ++historyGeneration.current;
    setHistoryError("");
    try { const result = await api.assignments(customer.customerUserId, false, targetPage); if (generation === historyGeneration.current) { setHistory(result); setHistoryPage(targetPage); } }
    catch (caught) { if (generation === historyGeneration.current) { setHistory(null); setHistoryError(failureText(caught, m)); } }
  }, [api, m]);
  const openHistory = (customer: AudienceMemberPage["rows"][number]) => {
    setHistoryCustomer(customer); setHistory(null); setHistoryOpen(true); void loadHistory(customer, 1);
  };

  // The dialog instance is keyed by the chosen action: changing it discards the mounted session.
  const binding = useMemo(() => {
    const referenceId = action === "ClearLevel" ? null : reference.id;
    return createAudienceAssignmentAdapter({
      bulk, action, referenceId,
      candidates: population.page,
      readTargets: population.readTargets,
      onUnknownOutcome: () => { setAssignmentError(m.unknownOutcome); setReceipt(null); },
      onBulkReceipt: setBulkReceipt,
      writeExplicit: async customers => {
        const result = await api.assign(action, referenceId, customers);
        return { changedCount: result.changedCount };
      },
    });
  }, [bulk, action, reference.id, population, api, m]);

  const columns = useMemo<GridColumnDef<AudienceCustomerRow>[]>(() => {
    const format = new Intl.NumberFormat(registry.locale.culture);
    const date = new Intl.DateTimeFormat(registry.locale.culture, {
      calendar: registry.locale.calendar === "jalali" ? "persian" : "gregory", dateStyle: "medium",
    });
    return [
      { id: "name", header: m.columnsName, accessor: row => row.displayName, width: 220, minWidth: 150, sticky: "start" },
      { id: "orders", header: m.columnsOrders, accessor: row => row.orderCount, cell: row => format.format(row.orderCount), width: 100, minWidth: 80 },
      { id: "activity", header: m.columnsActivity, accessor: row => row.lastOrderAt ?? "",
        cell: row => row.lastOrderAt ? date.format(new Date(row.lastOrderAt)) : "—", width: 140, minWidth: 110 },
      { id: "status", header: m.columnsStatus, accessor: row => row.status === "Active" ? m.activeStatus : m.inactiveStatus, width: 100, minWidth: 80 },
    ];
  }, [m, registry.locale.culture, registry.locale.calendar]);

  const labels = useMemo(() => ({
    selectAllMatchingLabel: m.selectAllMatchingLabel,
    resultCountLabel: (count: number) => customerAudienceText(m.resultCountTemplate, formatNumber(registry.locale.culture, count)),
    description: () => m.selectionDescription,
    confirmationTitle: m.confirmationTitle,
    confirmationDescription: (count: number) => customerAudienceText(m.confirmationTemplate, formatNumber(registry.locale.culture, count)) + " " + m.matchingReplacesExplicit,
    confirmLabel: m.confirmLabel,
    cancelLabel: m.cancel,
    processingLabel: m.processingLabel,
    completedLabel: (count: number) => customerAudienceText(m.completedTemplate, formatNumber(registry.locale.culture, count)),
    clearLabel: m.clearLabel,
    errorLabel: m.errorLabel,
    sessionErrorLabel: m.sessionErrorLabel,
    retryLabel: m.retryLabel,
    resolveError: (error: unknown) => {
      if (!(error instanceof AudienceApiError)) return m.errorLabel;
      if (error.status === 401 || error.status === 403) return m.selectionDenied;
      if (error.status === 409) return m.selectionConflict;
      if (error.status === 0 || error.status >= 500) return m.selectionUnavailable;
      return m.errorLabel;
    },
  }), [m, registry.locale.culture]);

  const confirmed = (selection: AppGridServerSelectionCommit) => {
    setAssignmentError("");
    setReceipt(selection.selectedCount);
    onChanged(selection.selectedCount);
  };

  const format = useMemo(() => new Intl.NumberFormat(registry.locale.culture), [registry.locale.culture]);
  const date = useMemo(() => new Intl.DateTimeFormat(registry.locale.culture, {
    calendar: registry.locale.calendar === "jalali" ? "persian" : "gregory", dateStyle: "medium", timeStyle: "short",
  }), [registry.locale.culture, registry.locale.calendar]);
  const day = useMemo(() => new Intl.DateTimeFormat(registry.locale.culture, {
    calendar: registry.locale.calendar === "jalali" ? "persian" : "gregory", dateStyle: "medium",
  }), [registry.locale.culture, registry.locale.calendar]);
  const pages = members ? Math.max(1, Math.ceil(members.total / PAGE_SIZE)) : 1;

  return (
    <section className="space-y-4" data-testid="audience-members-panel">
      {!reference.active ? <p role="status" className="rounded-xl border border-amber-200 bg-amber-50 px-3 py-2 text-xs text-amber-800" data-testid="audience-retired-notice">{m.referenceRetiredNotice}</p> : null}
      <div>
        <h3 className="text-sm font-bold text-gray-900">{m.membersTitle}</h3>
        <p className="mt-1 text-xs leading-6 text-gray-500">{m.membersHint}</p>
      </div>
      <div className="flex flex-wrap items-center gap-2">
        <span className="text-xs font-semibold" data-testid="audience-members-total">{members ? customerAudienceText(m.memberCount, format.format(members.total)) : "—"}</span>
        <Input className="h-8 w-56 text-xs" value={search} placeholder={m.memberSearch} data-testid="audience-members-search"
          onChange={event => setSearch(event.target.value)} onKeyDown={event => { if (event.key === "Enter") void loadMembers(1, search); }} />
        <Button type="button" tone="secondary" className="min-h-8 px-2 text-xs" disabled={loading || page <= 1} data-testid="audience-members-prev" onClick={() => void loadMembers(page - 1, search)}>{m.previous}</Button>
        <Button type="button" tone="secondary" className="min-h-8 px-2 text-xs" disabled={loading || page >= pages} data-testid="audience-members-next" onClick={() => void loadMembers(page + 1, search)}>{m.next}</Button>
        <span className="text-xs text-gray-500" data-testid="audience-members-page">{customerAudienceText(m.pageOf, format.format(page)) + " / " + format.format(pages)}</span>
        <Button type="button" tone="secondary" className="min-h-8 px-2 text-xs" disabled={loading} data-testid="audience-members-reload" onClick={() => void loadMembers(page, search)}>{m.refresh}</Button>
      </div>
      {failure ? <ErrorState title={m.loadFailed} detail={failure} onRetry={() => void loadMembers(page, search)} retryLabel={m.refresh} /> : null}
      {members && members.rows.length > 0 ? (
        <div className="overflow-x-auto rounded-ds border border-border">
          <table className="w-full min-w-[640px] border-collapse text-xs" data-testid="audience-members-table">
            <thead className="bg-gray-50 text-gray-600"><tr>
              <th scope="col" className="px-3 py-2 text-start">{m.memberName}</th>
              <th scope="col" className="px-3 py-2 text-start">{m.memberAssignedAt}</th>
              <th scope="col" className="px-3 py-2 text-start">{m.memberRevision}</th>
              <th scope="col" className="px-3 py-2 text-start">{m.actions}</th>
            </tr></thead>
            <tbody>{members.rows.map(row => <tr key={row.customerUserId} className="border-t border-border" data-testid={"audience-member-" + row.customerUserId}>
              <td className="px-3 py-2">{row.displayName}</td>
              <td className="px-3 py-2">{day.format(new Date(row.assignedAt))}</td>
              <td className="px-3 py-2" dir="ltr">{row.revision}</td>
              <td className="px-3 py-2"><Button type="button" tone="ghost" className="min-h-7 px-2 text-xs" data-testid={"audience-history-" + row.customerUserId}
                onClick={() => openHistory(row)}>{m.historyTitle}</Button></td>
            </tr>)}</tbody>
          </table>
        </div>
      ) : null}
      {members && members.total === 0 && !loading ? <p className="text-xs text-gray-500" data-testid="audience-members-empty">{m.noMembers}</p> : null}

      {historyOpen && historyCustomer ? (
        <section className="space-y-2 rounded-ds border border-border p-3" data-testid="audience-history-panel">
          <div className="flex flex-wrap items-center justify-between gap-2">
            <h3 className="text-sm font-bold text-gray-900">{m.historyTitle} — {historyCustomer.displayName}</h3>
            <Button type="button" tone="ghost" className="min-h-7 px-2 text-xs" data-testid="audience-history-close" onClick={() => { historyGeneration.current++; setHistoryOpen(false); setHistoryCustomer(null); }}>{m.close}</Button>
          </div>
          <p className="text-xs text-gray-500">{m.historyHint}</p>
          {historyError ? <p role="alert" className="text-xs text-red-700" data-testid="audience-history-error">{historyError}</p> : null}
          {history && history.rows.length > 0 ? (
            <table className="w-full border-collapse text-xs" data-testid="audience-history-table">
              <thead className="bg-gray-50 text-gray-600"><tr>
                <th scope="col" className="px-2 py-1 text-start">{m.referenceKind}</th>
                <th scope="col" className="px-2 py-1 text-start">{m.historyFrom}</th>
                <th scope="col" className="px-2 py-1 text-start">{m.historyTo}</th>
              </tr></thead>
              <tbody>{history.rows.map(row => <tr key={row.id} className="border-t border-border" data-testid={"audience-history-row-" + row.id}>
                <td className="px-2 py-1" dir="ltr">{row.referenceId}</td>
                <td className="px-2 py-1">{date.format(new Date(row.from))}</td>
                <td className="px-2 py-1">{row.to ? date.format(new Date(row.to)) : m.historyCurrent}</td>
              </tr>)}</tbody>
            </table>
          ) : null}
          {history && history.rows.length === 0 ? <p className="text-xs text-gray-500" data-testid="audience-history-empty">{m.historyEmpty}</p> : null}
          {history && history.total > PAGE_SIZE ? (
            <div className="flex items-center gap-2 text-xs">
              <Button type="button" tone="secondary" className="min-h-7 px-2 text-xs" disabled={historyPage <= 1}
                onClick={() => historyCustomer && void loadHistory(historyCustomer, historyPage - 1)}>{m.previous}</Button>
              <span>{customerAudienceText(m.pageOf, format.format(historyPage))}</span>
              <Button type="button" tone="secondary" className="min-h-7 px-2 text-xs" disabled={historyPage * PAGE_SIZE >= history.total}
                onClick={() => historyCustomer && void loadHistory(historyCustomer, historyPage + 1)}>{m.next}</Button>
            </div>
          ) : null}
        </section>
      ) : null}

      {canAssign ? (
        <div className="space-y-2 rounded-ds border border-border p-3" data-testid="audience-assignment-panel">
          <h3 className="text-sm font-bold text-gray-900">{m.assignmentTitle}</h3>
          <p className="text-xs leading-6 text-gray-500">{m.assignmentHint}</p>
          <div className="flex flex-wrap items-end gap-2">
            <label className="flex flex-col gap-1 text-xs">
              <span>{m.chooseAction}</span>
              <select className="h-8 rounded-ds border border-border bg-surface px-2" data-testid="audience-assignment-action" disabled={dialogOpen} value={action}
                onChange={event => { setAction(event.target.value as MutableAction); setSessionKey(key => key + 1); setReceipt(null); setBulkReceipt(null); setAssignmentError(""); }}>
                {reference.kind === "MembershipLevel"
                  ? <><option value="SetLevel">{m.actionSetLevel}</option><option value="ClearLevel">{m.actionClearLevel}</option></>
                  : <><option value="AddGroup">{m.actionAddGroup}</option><option value="RemoveGroup">{m.actionRemoveGroup}</option></>}
              </select>
            </label>
            <Button type="button" className="min-h-8 px-2 text-xs" disabled={!reference.active || dialogOpen}
              data-testid="audience-assignment-open" onClick={() => { setAssignmentError(""); setReceipt(null); setBulkReceipt(null); setSessionKey(key => key + 1); setDialogOpen(true); }}>{m.selectCustomers}</Button>
          </div>
          {!reference.active ? <p className="text-xs text-amber-700" data-testid="audience-assignment-retired">{m.excludeRetired}</p> : null}
          {assignmentError ? <p role="alert" className="text-xs text-red-700" data-testid="audience-assignment-error">{assignmentError}</p> : null}
          {receipt !== null ? <p className="text-xs text-emerald-700" data-testid="audience-assignment-receipt">
            {receipt > 0 ? customerAudienceText(m.assignmentApplied, format.format(receipt)) : m.noChange}
          </p> : null}
          {bulkReceipt ? <div className="break-words rounded-ds border border-border p-2 text-xs" data-testid="audience-bulk-receipt">
            <p>{m.operationId}: <span dir="ltr" className="font-mono">{bulkReceipt.operationId}</span></p>
            <p>{customerAudienceText(m.resultCountTemplate, format.format(bulkReceipt.matchedCount))}</p>
            <p>{customerAudienceText(m.receiptTemplate, format.format(bulkReceipt.changedCount))}</p>
            <p>{date.format(new Date(bulkReceipt.committedAt))}</p>
          </div> : null}
        </div>
      ) : null}

      {dialogOpen ? <AppGridSelectionDialog<AudienceCustomerRow>
        key={action + ":" + sessionKey + ":" + reloadToken}
        open={dialogOpen}
        onClose={() => { setDialogOpen(false); setReloadToken(token => token + 1); }}
        onConfirm={() => setDialogOpen(false)}
        onConfirmServerSelection={confirmed}
        title={m.assignmentDialogTitle}
        description={(action === "SetLevel" ? m.actionSetLevel : action === "ClearLevel" ? m.actionClearLevel : action === "AddGroup" ? m.actionAddGroup : m.actionRemoveGroup) + (action === "ClearLevel" ? "" : " — " + (reference.labels.find(label => label.languageId === registry.locale.languageId)?.text ?? reference.code)) + ". " + m.pickHint}
        columns={columns}
        queryAdapter={binding.queryAdapter}
        locale={locale}
        direction={registry.locale.direction}
        culture={registry.locale.culture}
        gridId={"customer-audience.assignment." + reference.kind + "." + action}
        testId="audience-assignment-dialog"
        allLabel={m.columnsName}
        selectedLabel={m.pendingTargets}
        confirmLabel={m.save}
        cancelLabel={m.cancel}
        emptyLabel={m.noMembers}
        rowNoun={{ fa: m.memberName, en: m.memberName }}
        pickerOptions={{ pageSize: PAGE_SIZE, searchDebounceMs: 250 }}
        serverSelection={{ adapter: binding.adapter, labels, explicitLimit: { maximum: AUDIENCE_EXPLICIT_LIMIT, label: m.explicitLimit }, lockMatchingSnapshot: true }}
      /> : null}
    </section>
  );
}

function formatNumber(culture: string, value: number): string {
  return new Intl.NumberFormat(culture).format(value);
}

function kindAction(kind: AudienceKind): MutableAction { return kind === "MembershipLevel" ? "SetLevel" : "AddGroup"; }
