"use client";

import { useCallback, useEffect, useMemo, useState } from "react";
import { Eye, Pencil, Plus, RefreshCw, Trash2 } from "lucide-react";
import {
  AppDataGrid,
  Button,
  Checkbox,
  Dialog,
  Field,
  Input,
  MessageBox,
  ToastRegion,
  Tabs,
  Select,
  useLegacyAdminGridDirectProps,
  createClientGridQueryAdapter,
} from "../../../design-system";
import type { GridColumnDef, GridServerQuery } from "../../../design-system/data-grid";
import { useLocale, useRegistryLocale } from "../../../lib/i18n/locale-context";
import { paymentMethodMessagesFor } from "../../../lib/i18n/messages";
import { loadAdminLanguages } from "../../admin-languages";
import { activePaymentMethodLanguages, type PaymentMethodLanguage } from "../model/payment-method-languages.ts";
import {
  createPaymentMethod,
  deletePaymentMethod,
  loadPaymentMethods,
  loadPaymentMethodManageCapability,
  updatePaymentMethod,
  type PaymentMethodRow,
  type PaymentMethodType,
  type PaymentMethodWrite,
} from "../api/payment-methods-api";

type Draft = {
  code: string;
  name: string;
  accountingCode: string;
  methodType: PaymentMethodType;
  isActive: boolean;
  sortOrder: string;
  translations: Record<string, string>;
  expectedUpdatedAt?: string;
};

const EMPTY_DRAFT: Draft = {
  code: "",
  name: "",
  accountingCode: "",
  methodType: "Gateway",
  isActive: true,
  sortOrder: "0",
  translations: {},
};


function draftFrom(row: PaymentMethodRow): Draft {
  return {
    code: row.code,
    name: row.name,
    accountingCode: row.accountingCode ?? "",
    methodType: row.methodType,
    isActive: row.isActive,
    sortOrder: String(row.sortOrder),
    translations: Object.fromEntries(row.translations.map((item) => [item.languageId, item.name])),
    expectedUpdatedAt: row.updatedAt,
  };
}

function makePayload(draft: Draft): PaymentMethodWrite {
  // Preserve existing translations for inactive/hidden languages; never erase them on a registry outage.
  const translations = Object.entries(draft.translations).filter(([, name]) => name.trim().length > 0)
    .map(([languageId, name]) => ({ languageId, name: name.trim() }));
  return {
    code: draft.code.trim(),
    name: draft.name.trim(),
    accountingCode: draft.accountingCode.trim() || null,
    methodType: draft.methodType,
    isActive: draft.isActive,
    sortOrder: Number(draft.sortOrder) || 0,
    translations,
    expectedUpdatedAt: draft.expectedUpdatedAt,
  };
}

export function AdminPaymentMethodsSettings() {
  const locale = useLocale();
  const registry = useRegistryLocale();
  const m = paymentMethodMessagesFor(locale);
  const typeLabels = useMemo<Record<PaymentMethodType, string>>(() => ({Gateway:m.gateway,Manual:m.manual,Wallet:m.wallet}), [m]);
  const [languagesReady, setLanguagesReady] = useState(false);
  const [canManage, setCanManage] = useState(false);
  const [deleteTarget, setDeleteTarget] = useState<PaymentMethodRow | null>(null);
  const [rows, setRows] = useState<PaymentMethodRow[]>([]);
  const [languages, setLanguages] = useState<PaymentMethodLanguage[]>([]);
  const [loading, setLoading] = useState(true);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  const [success, setSuccess] = useState("");
  const [editingId, setEditingId] = useState<string | null>(null);
  const [draft, setDraft] = useState<Draft>(EMPTY_DRAFT);

  const refresh = useCallback(async () => {
    setLoading(true);
    setError("");
    setLanguagesReady(false);
    setCanManage(false);
    const [methods, languagesResult, manage] = await Promise.all([loadPaymentMethods(), loadAdminLanguages(), loadPaymentMethodManageCapability()]);
    setCanManage(methods.ok && manage);
    if (!methods.ok) {
      setError(methods.denied ? m.denied : m.loadFailed);
      setRows([]);
    } else {
      setRows(methods.data);
    }
    if (languagesResult.state === "ok" && languagesResult.data) {
      const active = activePaymentMethodLanguages(languagesResult.data);
      setLanguages(active);
      setLanguagesReady(active.length > 0);
    } else {
      setLanguages([]);
    }
    setLoading(false);
  }, [m]);

  useEffect(() => {
    void refresh();
  }, [refresh]);

  const beginCreate = () => {
    if (!canManage) return;
    setEditingId("new");
    setDraft(EMPTY_DRAFT);
    setError("");
    setSuccess("");
  };

  const beginEdit = useCallback((row: PaymentMethodRow) => {
    setEditingId(row.id);
    setDraft(draftFrom(row));
    setError("");
    setSuccess("");
  }, []);

  const beginDelete = useCallback(async (row: PaymentMethodRow) => {
    if (!canManage) return;
    setBusy(true);
    setError("");
    setSuccess("");
    const result = await deletePaymentMethod(row.id, row.updatedAt);
    setDeleteTarget(null);
    setBusy(false);
    if (!result.ok) {
      setError(result.message === "payment.method.has_dependencies"
        ? m.dependencies
        : result.message === "payment.method.system_protected" ? m.systemProtected
          : result.message === "payment.method.concurrency_conflict" ? m.concurrency : m.deleteFailed);
      return;
    }
    setSuccess(m.deleted);
    await refresh();
  }, [refresh, m, canManage]);

  const save = async () => {
    if (!canManage || !editingId || !languagesReady || !registry.available) return;
    if (!draft.name.trim()) {
      setError(m.nameRequired);
      return;
    }
    if (editingId === "new" && !draft.code.trim()) {
      setError(m.codeRequired);
      return;
    }
    setBusy(true);
    setError("");
    setSuccess("");
    const payload = makePayload(draft);
    const result = editingId === "new"
      ? await createPaymentMethod(payload)
      : await updatePaymentMethod(editingId!, payload);
    setBusy(false);
    if (!result.ok) {
      setError(result.message === "payment.method.code_duplicate"
        ? m.duplicate
        : result.message === "payment.method.concurrency_conflict"
          ? m.concurrency
          : m.saveFailed);
      return;
    }
    setSuccess(editingId === "new" ? m.created : m.updated);
    setEditingId(null);
    setDraft(EMPTY_DRAFT);
    await refresh();
  };

  const columns = useMemo((): GridColumnDef<PaymentMethodRow>[] => [
    { id: "name", header: m.name, accessor: (row) => row.translations.find(t => t.languageId === registry.locale.languageId)?.name ?? row.name, cell: (row) => <strong>{row.translations.find(t => t.languageId === registry.locale.languageId)?.name ?? row.name}</strong>, width: 210, minWidth: 150, filterKind: "text", sortable: true },
    { id: "code", header: m.code, accessor: (row) => row.code, cell: (row) => <span dir="ltr" className="font-mono text-xs">{row.code}</span>, width: 150, minWidth: 110, filterKind: "text", sortable: true },
    { id: "type", header: m.type, accessor: (row) => typeLabels[row.methodType] ?? row.methodType, width: 170, minWidth: 120, filterKind: "text", sortable: true },
    { id: "accounting", header: m.accounting, accessor: (row) => row.accountingCode ?? "—", width: 140, minWidth: 100, filterKind: "text" },
    { id: "active", header: m.status, accessor: (row) => row.isActive ? m.active : m.inactive, cell: (row) => <span className={row.isActive ? "text-emerald-700" : "text-muted"}>{row.isActive ? m.active : m.inactive}</span>, width: 100, minWidth: 85, filterKind: "text" },
    { id: "sort", header: m.sort, accessor: (row) => row.sortOrder, width: 90, minWidth: 70, filterKind: "number", sortable: true },
    {
      id: "actions",
      header: m.actions,
      accessor: () => "",
      width: 120,
      minWidth: 100,
      cell: (row) => (
        <div className="flex items-center gap-1">
          {canManage ? <>
            <Button type="button" tone="ghost" className="min-h-8 px-2 text-xs" disabled={busy || loading} onClick={() => beginEdit(row)} aria-label={`${m.edit} ${row.name}`} data-testid={`payment-method-edit-${row.code}`}>
              <Pencil size={14} aria-hidden />
            </Button>
            <Button type="button" tone="ghost" className="min-h-8 px-2 text-xs text-danger" disabled={busy || loading || !row.canDelete} title={!row.canDelete ? m.deleteUnavailable : undefined} onClick={() => setDeleteTarget(row)} aria-label={`${m.remove} ${row.name}`} data-testid={`payment-method-delete-${row.code}`}>
              <Trash2 size={14} aria-hidden />
            </Button>
          </> : (
            <Button type="button" tone="ghost" className="min-h-8 px-2 text-xs" disabled={loading} onClick={() => beginEdit(row)} aria-label={`${m.view} ${row.name}`} data-testid={`payment-method-view-${row.code}`}>
              <Eye size={14} aria-hidden />
            </Button>
          )}
        </div>
      ),
    },
  ], [beginEdit, m, typeLabels, registry.locale.languageId, busy, loading, canManage]);

  const queryAdapter = useMemo(
    () => async (query: GridServerQuery) => createClientGridQueryAdapter(rows, columns)(query),
    [columns, rows],
  );
  const grid = useLegacyAdminGridDirectProps({
    gridId: "grid.admin.payment-methods",
    columns,
    queryAdapter,
    locale,
    direction: registry.locale.direction,
    statusFilterOptions: [],
  });

  return (
    <section className="min-w-0 space-y-4" data-testid="admin-payment-methods-settings">
      <div className="flex flex-wrap items-start justify-between gap-2">
        <div>
          <h2 className="text-sm font-bold text-gray-900">{m.title}</h2>
          <p className="mt-1 text-xs leading-6 text-gray-500">
            {m.hint}
          </p>
        </div>
        <div className="flex gap-2">
          <Button type="button" tone="secondary" className="min-h-9 px-3 text-xs" onClick={() => void refresh()} disabled={loading || busy} data-testid="payment-method-refresh">
            <RefreshCw size={14} aria-hidden /> {m.refresh}
          </Button>
          {canManage ? <Button type="button" className="min-h-9 px-3 text-xs" onClick={beginCreate} disabled={busy || loading || !languagesReady || !registry.available} data-testid="payment-method-create">
            <Plus size={14} aria-hidden /> {m.newMethod}
          </Button> : null}
        </div>
      </div>

      {error ? <p className="rounded-xl border border-red-200 bg-red-50 px-3 py-2 text-xs text-red-700" role="alert" data-testid="payment-method-error">{error}</p> : null}
      {success ? <div data-testid="payment-method-success"><ToastRegion message={success} /></div> : null}

      {canManage ? <MessageBox open={deleteTarget !== null} title={m.deleteTitle} text={m.deleteConfirm + " " + (deleteTarget?.name ?? "")} onClose={() => { if (!busy) setDeleteTarget(null); }} testId="payment-method-delete-confirm" actions={<><Button type="button" tone="secondary" disabled={busy} onClick={() => setDeleteTarget(null)}>{m.cancel}</Button><Button type="button" tone="ghost" className="text-danger" disabled={busy} onClick={() => { if (deleteTarget) void beginDelete(deleteTarget); }} data-testid="payment-method-delete-accept">{m.remove}</Button></>} /> : null}
      {editingId && (editingId !== "new" || canManage) ? (
        <Dialog open={editingId !== null} onClose={() => { if (!busy) setEditingId(null); }} title={!canManage ? m.viewTitle : editingId === "new" ? m.newTitle : m.editTitle} size="xl">
          <div data-testid="payment-method-form">
          <div className="grid gap-3 sm:grid-cols-2">
            <Field id="payment-method-code" label={m.codeLabel}>
              <Input dir="ltr" value={draft.code} onChange={(event) => setDraft((current) => ({ ...current, code: event.target.value }))} disabled={!canManage || editingId !== "new" || busy} data-testid="payment-method-code" />
            </Field>
            <Field id="payment-method-name" label={m.nameLabel}>
              <Input value={draft.name} onChange={(event) => setDraft((current) => ({ ...current, name: event.target.value }))} disabled={!canManage || busy} data-testid="payment-method-name" />
            </Field>
            <Field id="payment-method-accounting" label={m.accountingLabel}>
              <Input dir="ltr" value={draft.accountingCode} onChange={(event) => setDraft((current) => ({ ...current, accountingCode: event.target.value }))} disabled={!canManage || busy} data-testid="payment-method-accounting" />
            </Field>
            <Field id="payment-method-type" label={m.type}>
              <Select value={draft.methodType} onChange={(event) => setDraft((current) => ({ ...current, methodType: event.target.value as PaymentMethodType }))} disabled={!canManage || busy || editingId !== "new"} data-testid="payment-method-type">
                {(Object.keys(typeLabels) as PaymentMethodType[]).map((type) => <option key={type} value={type}>{typeLabels[type]}</option>)}
              </Select>
            </Field>
            <Field id="payment-method-sort" label={m.sort}>
              <Input type="number" min={0} value={draft.sortOrder} onChange={(event) => setDraft((current) => ({ ...current, sortOrder: event.target.value }))} disabled={!canManage || busy} data-testid="payment-method-sort" />
            </Field>
            <div className="flex items-end pb-2">
              <Checkbox label={m.activeLabel} checked={draft.isActive} onChange={(event) => setDraft((current) => ({ ...current, isActive: event.target.checked }))} disabled={!canManage || busy} data-testid="payment-method-active" />
            </div>
          </div>
          <div className="mt-3 border-t border-gray-100 pt-3">
            <p className="mb-2 text-xs font-bold text-gray-700">{m.translationHint}</p>
            {languages.length === 0 ? <p className="text-xs text-gray-500">{m.registryUnavailable}</p> : null}
            {languagesReady ? (
              <div className="min-w-0 [&_[role=tablist]]:flex-wrap" data-testid="payment-method-language-tabs">
                <Tabs
                  key={languages.map(language => language.languageId).join(":")}
                  tabs={languages.map(language => ({
                    id: language.languageId,
                    label: `${language.nativeName} (${language.code})`,
                    panel: (
                      <Field id={`payment-method-name-${language.code}`} label={`${m.nameLabel} — ${language.nativeName}`}>
                        <Input
                          dir={language.direction}
                          lang={language.culture}
                          value={draft.translations[language.languageId] ?? ""}
                          onChange={(event) => setDraft((current) => ({ ...current, translations: { ...current.translations, [language.languageId]: event.target.value } }))}
                          disabled={!canManage || busy}
                          data-testid={`payment-method-translation-${language.code}`}
                        />
                      </Field>
                    ),
                  }))}
                />
              </div>
            ) : null}
          </div>
          <div className="mt-4 flex justify-end gap-2">
            <Button type="button" tone="secondary" onClick={() => setEditingId(null)} disabled={busy}>{canManage ? m.cancel : m.close}</Button>
            {canManage ? <Button type="button" onClick={() => void save()} disabled={busy || !languagesReady || !registry.available} data-testid="payment-method-save">{busy ? m.saving : m.save}</Button> : null}
          </div>
        </div></Dialog>
      ) : null}

      <div className="min-w-0" data-testid="admin-payment-methods-grid">
        <AppDataGrid<PaymentMethodRow>
          {...grid}
          rowCountNoun={{ fa: "روش پرداخت", en: "payment methods" }}
          capabilities={{ search: true, advancedFilter: false, savedViews: false, columnManager: false, csvExport: false, excelExport: false, rowSelection: false }}
        />
      </div>
    </section>
  );
}




