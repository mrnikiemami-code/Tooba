"use client";

import { useCallback, useEffect, useMemo, useState } from "react";
import { Pencil, Plus, RefreshCw, Trash2 } from "lucide-react";
import {
  AppDataGrid,
  Button,
  Card,
  Checkbox,
  Field,
  Input,
  Select,
  useLegacyAdminGridDirectProps,
  createClientGridQueryAdapter,
} from "../../design-system";
import type { GridColumnDef, GridServerQuery } from "../../design-system/data-grid";
import { prepareAdminDevActor } from "./admin-api";
import {
  createPaymentMethod,
  deletePaymentMethod,
  loadPaymentMethodLanguages,
  loadPaymentMethods,
  updatePaymentMethod,
  type PaymentMethodLanguageRow,
  type PaymentMethodRow,
  type PaymentMethodType,
  type PaymentMethodWrite,
} from "./payment-methods-api";

type Draft = {
  code: string;
  name: string;
  accountingCode: string;
  methodType: PaymentMethodType;
  isActive: boolean;
  sortOrder: string;
  translations: Record<string, string>;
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

const TYPE_LABELS: Record<PaymentMethodType, string> = {
  Gateway: "درگاه آنلاین",
  Manual: "کارت به کارت / دستی",
  Wallet: "کیف پول",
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
  };
}

function makePayload(draft: Draft, languages: readonly PaymentMethodLanguageRow[]): PaymentMethodWrite {
  const translations = languages
    .filter((language) => (draft.translations[language.languageId] ?? "").trim().length > 0)
    .map((language) => ({ languageId: language.languageId, name: draft.translations[language.languageId].trim() }));
  return {
    code: draft.code.trim(),
    name: draft.name.trim(),
    accountingCode: draft.accountingCode.trim() || null,
    methodType: draft.methodType,
    isActive: draft.isActive,
    sortOrder: Number(draft.sortOrder) || 0,
    translations,
  };
}

export function AdminPaymentMethodsSettings() {
  const [rows, setRows] = useState<PaymentMethodRow[]>([]);
  const [languages, setLanguages] = useState<PaymentMethodLanguageRow[]>([]);
  const [loading, setLoading] = useState(true);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  const [success, setSuccess] = useState("");
  const [editingId, setEditingId] = useState<string | null>(null);
  const [draft, setDraft] = useState<Draft>(EMPTY_DRAFT);

  const refresh = useCallback(async () => {
    setLoading(true);
    setError("");
    await prepareAdminDevActor();
    const [methods, languagesResult] = await Promise.all([loadPaymentMethods(), loadPaymentMethodLanguages()]);
    if (!methods.ok) {
      setError(methods.denied ? "دسترسی به مرجع روش‌های پرداخت مجاز نیست." : methods.message ?? "بارگذاری روش‌های پرداخت ناموفق بود.");
      setRows([]);
    } else {
      setRows(methods.data);
    }
    if (languagesResult.ok) {
      setLanguages(languagesResult.data.filter((language) => language.active).sort((a, b) => a.sortOrder - b.sortOrder));
    }
    setLoading(false);
  }, []);

  useEffect(() => {
    void refresh();
  }, [refresh]);

  const beginCreate = () => {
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
    if (!window.confirm(`حذف روش پرداخت «${row.name}»؟ اگر سابقهٔ پرداخت داشته باشد حذف انجام نمی‌شود.`)) return;
    setBusy(true);
    setError("");
    setSuccess("");
    const result = await deletePaymentMethod(row.id);
    setBusy(false);
    if (!result.ok) {
      setError(result.message === "payment.method.has_dependencies"
        ? "این روش سابقهٔ پرداخت دارد؛ به‌جای حذف آن را غیرفعال کنید."
        : result.message ?? "حذف روش پرداخت ناموفق بود.");
      return;
    }
    setSuccess("روش پرداخت حذف شد.");
    await refresh();
  }, [refresh]);

  const save = async () => {
    if (!draft.name.trim()) {
      setError("نام روش پرداخت الزامی است.");
      return;
    }
    if (editingId === "new" && !draft.code.trim()) {
      setError("کد روش پرداخت الزامی است.");
      return;
    }
    setBusy(true);
    setError("");
    setSuccess("");
    const payload = makePayload(draft, languages);
    const result = editingId === "new"
      ? await createPaymentMethod(payload)
      : await updatePaymentMethod(editingId!, payload);
    setBusy(false);
    if (!result.ok) {
      setError(result.message === "payment.method.code_duplicate"
        ? "این کد روش پرداخت قبلاً استفاده شده است."
        : result.message === "payment.method.concurrency_conflict"
          ? "این روش توسط اپراتور دیگری تغییر کرده است؛ لیست را دوباره بارگذاری کنید."
          : result.message ?? "ذخیرهٔ روش پرداخت ناموفق بود.");
      return;
    }
    setSuccess(editingId === "new" ? "روش پرداخت ایجاد شد." : "تغییرات روش پرداخت ذخیره شد.");
    setEditingId(null);
    setDraft(EMPTY_DRAFT);
    await refresh();
  };

  const columns = useMemo((): GridColumnDef<PaymentMethodRow>[] => [
    { id: "name", header: "نام روش", accessor: (row) => row.name, cell: (row) => <strong>{row.name}</strong>, width: 210, minWidth: 150, filterKind: "text", sortable: true },
    { id: "code", header: "کد", accessor: (row) => row.code, cell: (row) => <span dir="ltr" className="font-mono text-xs">{row.code}</span>, width: 150, minWidth: 110, filterKind: "text", sortable: true },
    { id: "type", header: "نوع اجرا", accessor: (row) => TYPE_LABELS[row.methodType] ?? row.methodType, width: 170, minWidth: 120, filterKind: "text", sortable: true },
    { id: "accounting", header: "کد حساب", accessor: (row) => row.accountingCode ?? "—", width: 140, minWidth: 100, filterKind: "text" },
    { id: "active", header: "وضعیت", accessor: (row) => row.isActive ? "فعال" : "غیرفعال", cell: (row) => <span className={row.isActive ? "text-emerald-700" : "text-muted"}>{row.isActive ? "فعال" : "غیرفعال"}</span>, width: 100, minWidth: 85, filterKind: "text" },
    { id: "sort", header: "ترتیب", accessor: (row) => row.sortOrder, width: 90, minWidth: 70, filterKind: "number", sortable: true },
    {
      id: "actions",
      header: "عملیات",
      accessor: () => "",
      width: 120,
      minWidth: 100,
      cell: (row) => (
        <div className="flex items-center gap-1">
          <Button type="button" tone="ghost" className="min-h-8 px-2 text-xs" onClick={() => beginEdit(row)} aria-label={`ویرایش ${row.name}`} data-testid={`payment-method-edit-${row.code}`}>
            <Pencil size={14} aria-hidden />
          </Button>
          <Button type="button" tone="ghost" className="min-h-8 px-2 text-xs text-danger" onClick={() => void beginDelete(row)} aria-label={`حذف ${row.name}`} data-testid={`payment-method-delete-${row.code}`}>
            <Trash2 size={14} aria-hidden />
          </Button>
        </div>
      ),
    },
  ], [beginDelete, beginEdit]);

  const queryAdapter = useMemo(
    () => async (query: GridServerQuery) => createClientGridQueryAdapter(rows, columns)(query),
    [columns, rows],
  );
  const grid = useLegacyAdminGridDirectProps({
    gridId: "grid.admin.payment-methods",
    columns,
    queryAdapter,
    locale: "fa",
    direction: "rtl",
    statusFilterOptions: [],
  });

  return (
    <section className="min-w-0 space-y-4" data-testid="admin-payment-methods-settings">
      <div className="flex flex-wrap items-start justify-between gap-2">
        <div>
          <h2 className="text-sm font-bold text-gray-900">روش‌های پرداخت</h2>
          <p className="mt-1 text-xs leading-6 text-gray-500">
            مرجع مرکزی روش‌ها برای انتخاب‌گر پرداخت. ایجاد ردیف جدید هیچ درگاه یا قابلیت اجرایی جدیدی فعال نمی‌کند.
          </p>
        </div>
        <div className="flex gap-2">
          <Button type="button" tone="secondary" className="min-h-9 px-3 text-xs" onClick={() => void refresh()} disabled={loading || busy} data-testid="payment-method-refresh">
            <RefreshCw size={14} aria-hidden /> بازخوانی
          </Button>
          <Button type="button" className="min-h-9 px-3 text-xs" onClick={beginCreate} disabled={busy} data-testid="payment-method-create">
            <Plus size={14} aria-hidden /> روش جدید
          </Button>
        </div>
      </div>

      {error ? <p className="rounded-xl border border-red-200 bg-red-50 px-3 py-2 text-xs text-red-700" role="alert" data-testid="payment-method-error">{error}</p> : null}
      {success ? <p className="rounded-xl border border-emerald-200 bg-emerald-50 px-3 py-2 text-xs text-emerald-700" role="status" data-testid="payment-method-success">{success}</p> : null}

      {editingId ? (
        <Card className="!p-4"><div data-testid="payment-method-form">
          <div className="mb-3 flex items-center justify-between gap-2">
            <h3 className="text-sm font-bold text-gray-900">{editingId === "new" ? "روش پرداخت جدید" : "ویرایش روش پرداخت"}</h3>
            <Button type="button" tone="ghost" className="min-h-8 px-2 text-xs" onClick={() => setEditingId(null)}>بستن</Button>
          </div>
          <div className="grid gap-3 sm:grid-cols-2">
            <Field id="payment-method-code" label="کد پایدار (غیرقابل تغییر پس از ایجاد)">
              <Input dir="ltr" value={draft.code} onChange={(event) => setDraft((current) => ({ ...current, code: event.target.value }))} disabled={editingId !== "new" || busy} data-testid="payment-method-code" />
            </Field>
            <Field id="payment-method-name" label="نام نمایشی *">
              <Input value={draft.name} onChange={(event) => setDraft((current) => ({ ...current, name: event.target.value }))} disabled={busy} data-testid="payment-method-name" />
            </Field>
            <Field id="payment-method-accounting" label="کد حساب (اختیاری)">
              <Input dir="ltr" value={draft.accountingCode} onChange={(event) => setDraft((current) => ({ ...current, accountingCode: event.target.value }))} disabled={busy} data-testid="payment-method-accounting" />
            </Field>
            <Field id="payment-method-type" label="نوع اجرا">
              <Select value={draft.methodType} onChange={(event) => setDraft((current) => ({ ...current, methodType: event.target.value as PaymentMethodType }))} disabled={busy} data-testid="payment-method-type">
                {(Object.keys(TYPE_LABELS) as PaymentMethodType[]).map((type) => <option key={type} value={type}>{TYPE_LABELS[type]}</option>)}
              </Select>
            </Field>
            <Field id="payment-method-sort" label="ترتیب">
              <Input type="number" min={0} value={draft.sortOrder} onChange={(event) => setDraft((current) => ({ ...current, sortOrder: event.target.value }))} disabled={busy} data-testid="payment-method-sort" />
            </Field>
            <div className="flex items-end pb-2">
              <Checkbox label="فعال برای انتخاب‌های جدید" checked={draft.isActive} onChange={(event) => setDraft((current) => ({ ...current, isActive: event.target.checked }))} disabled={busy} data-testid="payment-method-active" />
            </div>
          </div>
          <div className="mt-3 border-t border-gray-100 pt-3">
            <p className="mb-2 text-xs font-bold text-gray-700">نام‌های محلی‌شده (اختیاری؛ در صورت خالی بودن نام نمایشی استفاده می‌شود)</p>
            {languages.length === 0 ? <p className="text-xs text-gray-500">زبان فعالی از رجیستری Localization دریافت نشد.</p> : null}
            <div className="grid gap-2 sm:grid-cols-2">
              {languages.map((language) => (
                <Field key={language.languageId} id={`payment-method-name-${language.code}`} label={`${language.nativeName} (${language.code})`}>
                  <Input
                    value={draft.translations[language.languageId] ?? ""}
                    onChange={(event) => setDraft((current) => ({ ...current, translations: { ...current.translations, [language.languageId]: event.target.value } }))}
                    disabled={busy}
                    data-testid={`payment-method-translation-${language.code}`}
                  />
                </Field>
              ))}
            </div>
          </div>
          <div className="mt-4 flex justify-end gap-2">
            <Button type="button" tone="secondary" onClick={() => setEditingId(null)} disabled={busy}>انصراف</Button>
            <Button type="button" onClick={() => void save()} disabled={busy} data-testid="payment-method-save">{busy ? "در حال ذخیره…" : "ذخیره"}</Button>
          </div>
        </div></Card>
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

