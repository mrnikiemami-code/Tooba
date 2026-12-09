"use client";

import { useCallback, useEffect, useMemo, useState } from "react";
import type { FormEvent } from "react";
import { Pencil, Plus, RefreshCw, Undo2 } from "lucide-react";
import {
  AppDataGrid, Button, Dialog, ErrorState, Field, Input, MessageBox, ToastRegion, Tabs,
  createClientGridQueryAdapter, useLegacyAdminGridDirectProps,
} from "../../../design-system";
import type { GridColumnDef } from "../../../design-system/data-grid";
import { useLocale, useRegistryLocale } from "../../../lib/i18n/locale-context";
import { customerAudienceMessagesFor, customerAudienceText, type CustomerAudienceMessages } from "../../../lib/i18n/customer-audience-messages.ts";
import { loadAdminLanguages } from "../../admin-languages";
import {
  AudienceApiError, createAudienceApi, type AudienceKind, type AudienceLabel, type AudienceOwner, type AudienceReferenceRow,
} from "../api/audience-api.ts";
import { CustomerAudienceMembersPanel } from "./customer-audience-members-panel.tsx";

type Draft = { row: AudienceReferenceRow | null; code: string; labels: Record<string, string> };

const EMPTY_DRAFT: Draft = { row: null, code: "", labels: {} };

function failureText(error: unknown, m: CustomerAudienceMessages): string {
  if (!(error instanceof AudienceApiError)) return m.unavailable;
  if (error.status === 401 || error.status === 403) return m.denied;
  if (error.code === "customer-audience.conflict") return m.conflict;
  if (error.code === "customer-audience.retired") return m.retiredConflict;
  if (error.code === "customer-audience.language_invalid") return m.languageInvalid;
  if (error.status === 0 || error.status >= 500) return m.unavailable;
  return m.saveFailed;
}

/** Reference list over the owner route with a bounded page adapter; a row opens members/assignment. */
export function CustomerAudienceReferences({ owner, canManage, canAssign }: {
  owner: AudienceOwner;
  canManage: boolean;
  canAssign: boolean;
}) {
  const locale = useLocale();
  const registry = useRegistryLocale();
  const m = customerAudienceMessagesFor(locale);
  const api = useMemo(() => createAudienceApi(owner), [owner]);
  const [kind, setKind] = useState<AudienceKind>("MembershipLevel");
  const [includeInactive, setIncludeInactive] = useState(false);
  const [rows, setRows] = useState<AudienceReferenceRow[]>([]);
  const [total, setTotal] = useState(0);
  const [page, setPage] = useState(1);
  const [search, setSearch] = useState("");
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string>("");
  const [message, setMessage] = useState("");
  const [busy, setBusy] = useState(false);
  const [draft, setDraft] = useState<Draft | null>(null);
  const [retireTarget, setRetireTarget] = useState<AudienceReferenceRow | null>(null);
  const [openRow, setOpenRow] = useState<AudienceReferenceRow | null>(null);
  const [languages, setLanguages] = useState<{ languageId: string; code: string; nativeName: string; direction: "rtl" | "ltr"; culture: string }[]>([]);

  const load = useCallback(async (targetPage = page, targetSearch = search, targetKind = kind, targetInactive = includeInactive) => {
    setLoading(true); setError("");
    try {
      const result = await api.references(targetKind, targetPage, targetSearch, !targetInactive);
      setRows(result.rows); setTotal(result.total); setPage(result.page);
      setOpenRow(current => current
        ? result.rows.find(row => row.id === current.id && row.kind === current.kind) ?? current
        : null);
    } catch (caught) {
      setRows([]); setTotal(0);
      setError(caught instanceof AudienceApiError && (caught.status === 401 || caught.status === 403) ? m.denied
        : caught instanceof AudienceApiError && caught.status !== 0 && caught.status < 500 ? m.loadFailed : m.unavailable);
    } finally { setLoading(false); }
  }, [api, page, search, kind, includeInactive, m.denied, m.loadFailed, m.unavailable]);

  useEffect(() => {
    let current = true;
    void loadAdminLanguages().then(result => {
      if (!current || result.state !== "ok" || !result.data) return;
      setLanguages(result.data.filter(row => row.languageId && row.active).map(row => ({
        languageId: row.languageId!, code: row.code, nativeName: row.nativeName, direction: row.direction,
        culture: row.culture,
      })));
    });
    return () => { current = false; };
  }, []);
  useEffect(() => { void load(); }, [load]);

  const label = (row: AudienceReferenceRow) => row.labels.find(item => item.languageId === registry.locale.languageId)?.text
    ?? row.labels[0]?.text ?? row.code;

  const openDraft = (row: AudienceReferenceRow | null) => {
    setMessage(""); setError("");
    setDraft(row
      ? { row, code: row.code, labels: Object.fromEntries(row.labels.map(item => [item.languageId, item.text])) }
      : { ...EMPTY_DRAFT, labels: {} });
  };

  const submit = async (event: FormEvent) => {
    event.preventDefault();
    if (!draft || busy) return;
    const labels: AudienceLabel[] = languages.map(language => ({ languageId: language.languageId, text: (draft.labels[language.languageId] ?? "").trim() }))
      .filter(item => item.text.length > 0);
    if (!draft.row && !draft.code.trim()) { setError(m.codeRequired); return; }
    if (labels.length === 0) { setError(m.labelRequired); return; }
    setBusy(true); setError("");
    try {
      if (draft.row) {
        await api.rename(draft.row.kind, draft.row.id, draft.row.revision, labels);
        setMessage(m.renamed);
      } else {
        await api.create(kind, draft.code, labels);
        setMessage(m.created);
      }
      setDraft(null); await load();
    } catch (caught) {
      setError(failureText(caught, m));
      // A revision conflict is not retried blindly: reload the authoritative rows and ask the user to review.
      if (caught instanceof AudienceApiError && caught.code === "customer-audience.conflict") await load();
    } finally { setBusy(false); }
  };

  const retire = async (row: AudienceReferenceRow, revert: boolean) => {
    setBusy(true); setError(""); setMessage("");
    try {
      await api.setRetired(row.kind, row.id, row.revision, !revert);
      setMessage(revert ? m.reactivated : m.retiredDone);
      setRetireTarget(null); await load();
    } catch (caught) {
      setError(failureText(caught, m));
      if (caught instanceof AudienceApiError && caught.code === "customer-audience.conflict") await load();
    } finally { setBusy(false); }
  };

  const columns = useMemo((): GridColumnDef<AudienceReferenceRow>[] => [
    { id: "label", header: m.labelsColumn, accessor: label, cell: row => <button type="button" className="text-start font-semibold text-primary underline-offset-2 hover:underline" onClick={() => setOpenRow(row)} data-testid={"audience-row-" + row.code}>{label(row)}</button>, width: 260, minWidth: 160 },
    { id: "code", header: m.code, accessor: row => row.code, cell: row => <span dir="ltr" className="font-mono text-xs">{row.code}</span>, width: 200, minWidth: 120 },
    { id: "status", header: m.status, accessor: row => row.active ? m.active : m.retired, cell: row => <span className={row.active ? "text-emerald-700" : "text-muted"} data-testid={"audience-status-" + row.code}>{row.active ? m.active : m.retired}</span>, width: 110, minWidth: 90 },
    { id: "revision", header: m.revision, accessor: row => row.revision, width: 90, minWidth: 70 },
    {
      id: "actions", header: m.actions, accessor: () => "", width: 260, minWidth: 220,
      cell: row => <div className="flex items-center gap-1">
        <Button type="button" tone="ghost" className="min-h-8 px-2 text-xs" data-testid={"audience-members-" + row.code} onClick={() => setOpenRow(row)}>{m.members}</Button>
        <Button type="button" tone="ghost" className="min-h-8 px-2 text-xs" disabled={!canManage} data-testid={"audience-edit-" + row.code} onClick={() => openDraft(row)} aria-label={m.editLabels}><Pencil size={13} aria-hidden /></Button>
        <Button type="button" tone="ghost" className={"min-h-8 px-2 text-xs " + (row.active ? "text-danger" : "")} disabled={!canManage || busy}
          data-testid={"audience-" + (row.active ? "retire-" : "reactivate-") + row.code}
          onClick={() => row.active ? setRetireTarget(row) : void retire(row, true)}>{row.active ? <Undo2 size={13} aria-hidden /> : m.reactivate}</Button>
      </div>,
    },
  ], [m, busy, canManage, registry.locale.languageId]); // eslint-disable-line react-hooks/exhaustive-deps

  const queryAdapter = useMemo(() => createClientGridQueryAdapter(rows, columns), [rows, columns]);
  const grid = useLegacyAdminGridDirectProps({ gridId: "grid.admin.customer-audience." + kind, columns, queryAdapter,
    locale, direction: registry.locale.direction, statusFilterOptions: [] });
  const pages = Math.max(1, Math.ceil(total / 20));

  return (
    <section className="min-w-0 space-y-4" data-testid="customer-audience-references">
      <div className="flex flex-wrap items-end justify-between gap-2">
        <div className="min-w-0">
          <h2 className="text-sm font-bold text-gray-900">{m.pageTitle}</h2>
          <p className="mt-1 max-w-3xl text-xs leading-6 text-gray-500">{m.pageHint}</p>
        </div>
        <div className="flex flex-wrap gap-2">
          <label className="flex items-center gap-1 text-xs">
            <span>{m.referenceKind}</span>
            <select className="h-9 rounded-ds border border-border bg-surface px-2" value={kind} data-testid="audience-kind"
              onChange={event => { const next = event.target.value as AudienceKind; setKind(next); setOpenRow(null); setPage(1); void load(1, search, next, includeInactive); }}>
              <option value="MembershipLevel">{m.kindMembershipLevel}</option>
              <option value="CustomerGroup">{m.kindCustomerGroup}</option>
            </select>
          </label>
          <label className="flex items-center gap-1 text-xs">
            <input type="checkbox" checked={includeInactive} data-testid="audience-include-inactive"
              onChange={event => { setIncludeInactive(event.target.checked); void load(1, search, kind, event.target.checked); }} />
            {m.includeInactive}
          </label>
          <Input value={search} placeholder={m.searchPlaceholder} className="h-9 w-56" data-testid="audience-search"
            onChange={event => setSearch(event.target.value)}
            onKeyDown={event => { if (event.key === "Enter") void load(1, search, kind, includeInactive); }} />
          <Button type="button" tone="secondary" className="min-h-9 px-3 text-xs" disabled={loading} data-testid="audience-reload" onClick={() => void load(1, search, kind, includeInactive)}>
            <RefreshCw size={13} aria-hidden /> {m.refresh}
          </Button>
          <Button type="button" className="min-h-9 px-3 text-xs" disabled={!canManage || languages.length === 0} data-testid="audience-create" onClick={() => openDraft(null)}>
            <Plus size={13} aria-hidden /> {m.newReference}
          </Button>
        </div>
      </div>
      {!canManage ? <p className="text-xs text-gray-500" data-testid="audience-view-only">{m.viewOnly}</p> : null}
      {error ? <p role="alert" className="rounded-xl border border-red-200 bg-red-50 px-3 py-2 text-xs text-red-700" data-testid="audience-error">{error}</p> : null}
      {message ? <div data-testid="audience-success"><ToastRegion message={message} /></div> : null}
      {error && rows.length === 0 ? <ErrorState title={m.loadFailed} detail={error} onRetry={() => void load()} retryLabel={m.refresh} /> : (
        <div className="min-w-0" data-testid="audience-grid"><AppDataGrid<AudienceReferenceRow> {...grid} rowCountNoun={{ fa: m.kindMembershipLevel, en: m.kindCustomerGroup }}
          capabilities={{ search: false, advancedFilter: false, savedViews: false, columnManager: false, csvExport: false, excelExport: false, rowSelection: false }} /></div>
      )}
      <nav className="flex items-center gap-2 text-xs" aria-label={m.members}>
        <Button type="button" tone="secondary" className="min-h-8 px-2 text-xs" disabled={loading || page <= 1} data-testid="audience-prev" onClick={() => void load(page - 1, search, kind, includeInactive)}>{m.previous}</Button>
        <span data-testid="audience-page">{customerAudienceText(m.pageOf, page) + " / " + pages}</span>
        <Button type="button" tone="secondary" className="min-h-8 px-2 text-xs" disabled={loading || page >= pages} data-testid="audience-next" onClick={() => void load(page + 1, search, kind, includeInactive)}>{m.next}</Button>
      </nav>

      <MessageBox open={retireTarget !== null} title={m.retire}
        text={retireTarget ? m.retireConfirm + " " + retireTarget.code : m.retireConfirm}
        onClose={() => { if (!busy) setRetireTarget(null); }} testId="audience-retire-confirm"
        actions={<><Button type="button" tone="secondary" disabled={busy} onClick={() => setRetireTarget(null)}>{m.cancel}</Button>
          <Button type="button" tone="ghost" className="text-danger" disabled={busy} data-testid="audience-retire-accept" onClick={() => retireTarget && void retire(retireTarget, false)}>{m.retire}</Button></>} />

      {draft ? (
        <Dialog open onClose={() => { if (!busy) setDraft(null); }} title={draft.row ? m.editLabels : m.newReference} size="lg">
          <form onSubmit={submit} data-testid="audience-form" className="space-y-3">
            <Field id="audience-code" label={m.codeLabel}>
              <Input dir="ltr" lang="en" value={draft.code} disabled={Boolean(draft.row) || busy} data-testid="audience-code"
                onChange={event => setDraft(current => current && { ...current, code: event.target.value })} />
            </Field>
            <p className="text-xs text-gray-500">{languages.length ? m.labelHint : m.registryUnavailable}</p>
            {languages.length ? <div className="min-w-0 [&_[role=tablist]]:flex-wrap" data-testid="audience-language-tabs"><Tabs key={languages.map(language => language.languageId).join(":")}
              tabs={languages.map(language => ({ id: language.languageId, label: language.nativeName + " (" + language.code + ")",
                panel: <Field id={"audience-label-" + language.code} label={language.nativeName}><Input dir={language.direction} lang={language.culture}
                  value={draft.labels[language.languageId] ?? ""} data-testid={"audience-label-" + language.code}
                  onChange={event => setDraft(current => current && { ...current, labels: { ...current.labels, [language.languageId]: event.target.value } })} /></Field> }))} /></div> : null}
            {error ? <p role="alert" className="text-xs text-red-700">{error}</p> : null}
            <div className="flex justify-end gap-2">
              <Button type="button" tone="secondary" disabled={busy} onClick={() => setDraft(null)}>{m.cancel}</Button>
              <Button type="submit" disabled={busy || languages.length === 0} data-testid="audience-save">{busy ? m.saving : m.save}</Button>
            </div>
          </form>
        </Dialog>
      ) : null}

      {openRow ? (
        <Dialog open onClose={() => setOpenRow(null)} title={label(openRow) + " — " + openRow.code} size="2xl">
          <CustomerAudienceMembersPanel owner={owner} reference={openRow} canAssign={canAssign} onChanged={() => void load()} />
        </Dialog>
      ) : null}
    </section>
  );
}
