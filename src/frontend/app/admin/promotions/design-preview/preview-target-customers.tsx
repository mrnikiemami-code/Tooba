"use client";

import { useMemo, useState, type ComponentType } from "react";
import { ListChecks, Users } from "lucide-react";
import {
  AppConditionBuilder,
  AppDataGrid,
  AppGridSelectionDialog,
  Button,
  Card,
  Radio,
  createClientGridQueryAdapter,
  formatJalaliDate,
  useLegacyAdminGridDirectProps,
  type AppConditionField,
  type AppConditionValueEditorProps,
} from "../../../../design-system";
import type { GridColumnDef, GridServerQuery } from "../../../../design-system/data-grid";
import type { AppGridFilterColumnDef } from "../../../../design-system/app-data-grid/filter-column-def";
import { loadAdminCustomers, queryAdminCustomersGrid, type AdminCustomerRow } from "../../../../features/admin-customers";
import {
  PREVIEW_CUSTOMER_GROUPS,
  PREVIEW_MEMBERSHIP_LEVELS,
} from "./preview-fixtures.ts";
import {
  PREVIEW_CUSTOMER_FIELD_NAMES,
  previewEmptyCustomerTarget,
  previewCustomerTargetIssue,
  previewSelectedCustomers,
  type PreviewCustomerTarget,
} from "./preview-model.ts";
import { previewTextFor, type PreviewCampaign, type PreviewLocale } from "./preview-model.ts";
import type { PreviewMessages } from "./preview-i18n.ts";

type CustomerTableRow = AdminCustomerRow & { customerCode: string; customerGroup: string; membershipTier: string };

function stableSeed(id: string): number {
  return [...id].reduce((seed, char) => (seed * 31 + char.charCodeAt(0)) >>> 0, 7);
}

function customerGroupLabel(id: string, locale: "fa" | "en"): string {
  const entry = PREVIEW_CUSTOMER_GROUPS.find((row) => row.id === id);
  return entry ? previewTextFor(entry.labels, locale === "fa" ? "lang-fa" : "lang-en") : id;
}

function membershipTierLabel(id: string, locale: "fa" | "en"): string {
  const entry = PREVIEW_MEMBERSHIP_LEVELS.find((row) => row.id === id);
  return entry ? previewTextFor(entry.labels, locale === "fa" ? "lang-fa" : "lang-en") : id;
}

function enrichCustomer(row: AdminCustomerRow): CustomerTableRow {
  const seed = stableSeed(row.id);
  return {
    ...row,
    customerCode: (row as Partial<CustomerTableRow>).customerCode ?? `C-${(seed % 900000 + 100000).toString()}`,
    customerGroup: (row as Partial<CustomerTableRow>).customerGroup ?? PREVIEW_CUSTOMER_GROUPS[seed % PREVIEW_CUSTOMER_GROUPS.length]!.id,
    membershipTier: (row as Partial<CustomerTableRow>).membershipTier ?? PREVIEW_MEMBERSHIP_LEVELS[(seed >> 3) % PREVIEW_MEMBERSHIP_LEVELS.length]!.id,
  };
}

const customerColumns: GridColumnDef<AdminCustomerRow>[] = [
  { id: "name", header: "مشتری", accessor: (row) => row.displayName, cell: (row) => <strong>{row.displayName}</strong>, width: 220, minWidth: 150, maxWidth: 300, sticky: "start", filterKind: "text", sortable: true },
  { id: "contact", header: "راه ارتباطی", accessor: (row) => row.contact, width: 160, minWidth: 120, maxWidth: 220, filterKind: "text" },
  { id: "orders", header: "تعداد سفارش", accessor: (row) => row.orderCount, cell: (row) => row.orderCount.toLocaleString("fa-IR"), width: 120, minWidth: 95, maxWidth: 150, sortable: true },
  { id: "activity", header: "آخرین فعالیت", accessor: (row) => row.lastActivityAt ?? "", cell: (row) => (row.lastActivityAt ? formatJalaliDate(row.lastActivityAt, "fa") : "—"), width: 130, minWidth: 105, maxWidth: 170, sortable: true },
  { id: "status", header: "وضعیت", accessor: (row) => row.status, width: 110, minWidth: 90, maxWidth: 150, filterKind: "status" },
];

/** Existing authorized customer query; Host query is currently 500 in DEV, so the existing GET adapter is a bounded preview fallback. */
async function customerQuery(query: Parameters<typeof queryAdminCustomersGrid>[0]) {
  const page = (await queryAdminCustomersGrid(query)).page;
  if (page.rows.length > 0 || page.total > 0) return page;
  const listed = await loadAdminCustomers();
  if (listed.state === "ok" && listed.data) return createClientGridQueryAdapter(listed.data, customerColumns)(query);
  return page;
}

function selectedRows(value: unknown): CustomerTableRow[] {
  if (!Array.isArray(value)) return [];
  return value.flatMap((item) => {
    if (!item || typeof item !== "object") return [];
    const row = item as Partial<AdminCustomerRow>;
    if (!row.id) return [];
    return [enrichCustomer({ id: row.id, actorUserId: row.actorUserId ?? row.id, displayName: row.displayName ?? row.id, contact: row.contact ?? "—", orderCount: row.orderCount ?? 0, lastActivityAt: row.lastActivityAt ?? null, status: row.status ?? "Active" })];
  });
}

function CustomerValueEditor({
  field,
  value,
  onChange,
  locale,
  messages,
}: AppConditionValueEditorProps & { messages: PreviewMessages }) {
  const [open, setOpen] = useState(false);
  const rows = selectedRows(value);
  return (
    <div className="min-w-0 space-y-1">
      {rows.length > 0 ? <p className="text-[11px] text-muted">{rows.length.toLocaleString(locale === "fa" ? "fa-IR" : "en-US")} {messages.customerPicked}</p> : null}
      <Button type="button" tone="secondary" className="min-h-9 w-full px-2 text-xs" onClick={() => setOpen(true)}>
        {messages.customerPick}
      </Button>
      <AppGridSelectionDialog<AdminCustomerRow>
        open={open}
        onClose={() => setOpen(false)}
        onConfirm={(next) => {
          onChange(next);
          setOpen(false);
        }}
        title={messages.customerPickerTitle}
        description={messages.customerPickerDescription}
        columns={customerColumns}
        queryAdapter={customerQuery}
        initialSelected={rows}
        locale={locale}
        gridId={`grid.promotion.customer-target.${field.name}`}
        testId="promotion-customer-picker"
        allLabel={messages.customerPickerAll}
        selectedLabel={messages.customerPickerSelected}
        confirmLabel={messages.customerPickerConfirm}
        cancelLabel={messages.customerPickerCancel}
        emptyLabel={messages.customerPickerEmpty}
        rowNoun={{ fa: "مشتری", en: "customers" }}
      />
    </div>
  );
}

export function PreviewTargetCustomers({
  campaign,
  locale,
  messages,
  onChange,
}: {
  campaign: PreviewCampaign;
  locale: PreviewLocale;
  messages: PreviewMessages;
  onChange: (target: PreviewCustomerTarget) => void;
}) {
  const fa = locale === "fa";
  const [pane, setPane] = useState<"choose" | "selected">("choose");
  const target = campaign.targetCustomers ?? previewEmptyCustomerTarget();
  const issue = previewCustomerTargetIssue(target);
  const selectedCustomerRows = useMemo(
    () => previewSelectedCustomers(target).map((row) => enrichCustomer(row as AdminCustomerRow)),
    [target.include],
  );
  const selectedTableColumns = useMemo((): GridColumnDef<CustomerTableRow>[] => [
    { id: "name", header: messages.customerTableName, accessor: (row) => row.displayName, cell: (row) => <strong>{row.displayName}</strong>, width: 200, minWidth: 140, maxWidth: 280, sticky: "start", filterKind: "text", sortable: true },
    { id: "customerCode", header: messages.customerTableCode, accessor: (row) => row.customerCode, width: 130, minWidth: 100, maxWidth: 170, filterKind: "text", sortable: true },
    { id: "customerGroup", header: messages.customerTableGroup, accessor: (row) => customerGroupLabel(row.customerGroup, locale), width: 150, minWidth: 110, maxWidth: 200, filterKind: "text", sortable: true },
    { id: "membershipTier", header: messages.customerTableTier, accessor: (row) => membershipTierLabel(row.membershipTier, locale), width: 140, minWidth: 110, maxWidth: 190, filterKind: "text", sortable: true },
  ], [locale, messages]);
  const selectedTableAdvancedFilters = useMemo((): AppGridFilterColumnDef[] => [
    { id: "name", header: messages.customerTableName, filterKind: "text" },
    { id: "customerCode", header: messages.customerTableCode, filterKind: "text" },
    { id: "customerGroup", header: messages.customerTableGroup, filterKind: "text" },
    { id: "membershipTier", header: messages.customerTableTier, filterKind: "text" },
  ], [messages]);
  const selectedCustomerAdapter = useMemo(
    () => async (query: GridServerQuery) =>
      createClientGridQueryAdapter(selectedCustomerRows, selectedTableColumns)(query),
    [selectedCustomerRows, selectedTableColumns],
  );
  const selectedCustomersGrid = useLegacyAdminGridDirectProps({
    gridId: "grid.promotion.target.customers.selected",
    columns: selectedTableColumns,
    queryAdapter: selectedCustomerAdapter,
    locale,
    direction: fa ? "rtl" : "ltr",
    statusFilterOptions: [],
  });
  const fields = useMemo((): AppConditionField[] => [
    {
      name: PREVIEW_CUSTOMER_FIELD_NAMES.membershipTier,
      labelFa: messages.customerFieldMembership,
      labelEn: messages.customerFieldMembership,
      valueEditor: "multi",
      options: PREVIEW_MEMBERSHIP_LEVELS.map((entry) => ({ value: entry.id, labelFa: previewTextFor(entry.labels, "lang-fa"), labelEn: previewTextFor(entry.labels, "lang-en") })),
    },
    {
      name: PREVIEW_CUSTOMER_FIELD_NAMES.customerSegment,
      labelFa: messages.customerFieldGroup,
      labelEn: messages.customerFieldGroup,
      valueEditor: "multi",
      options: PREVIEW_CUSTOMER_GROUPS.map((entry) => ({ value: entry.id, labelFa: previewTextFor(entry.labels, "lang-fa"), labelEn: previewTextFor(entry.labels, "lang-en") })),
    },
    {
      name: PREVIEW_CUSTOMER_FIELD_NAMES.customerPartyId,
      labelFa: messages.customerFieldDirect,
      labelEn: messages.customerFieldDirect,
      valueEditor: "customer-picker",
    },
  ], [messages]);

  const DirectEditor = (props: AppConditionValueEditorProps) => <CustomerValueEditor {...props} messages={messages} />;
  const valueEditors = { "customer-picker": DirectEditor } as Partial<Record<AppConditionField["valueEditor"], ComponentType<AppConditionValueEditorProps>>>;

  const patch = (next: Partial<PreviewCustomerTarget>) => onChange({ ...target, ...next });

  return (
    <section className="min-w-0 space-y-3" data-testid="promotion-preview-target-customers">
      <div className="flex flex-wrap items-center justify-between gap-2 rounded-ds border border-border bg-secondary/30 p-2">
        <div className="flex items-center gap-2 text-foreground">
          <Users size={16} aria-hidden />
          <span className="text-xs font-black">{messages.navCustomers}</span>
        </div>
        <div className="flex rounded-full border border-border bg-surface p-0.5" role="tablist" aria-label={messages.navCustomers}>
          <Button type="button" role="tab" aria-selected={pane === "choose"} tone={pane === "choose" ? "primary" : "ghost"} className="min-h-8 rounded-full px-3 text-xs" onClick={() => setPane("choose")} data-testid="promotion-target-pane-choose">
            {messages.customerPaneChoose}
          </Button>
          <Button type="button" role="tab" aria-selected={pane === "selected"} tone={pane === "selected" ? "primary" : "ghost"} className="min-h-8 rounded-full px-3 text-xs" onClick={() => setPane("selected")} data-testid="promotion-target-pane-selected">
            <ListChecks size={14} aria-hidden />
            {messages.customerPaneSelected}
            {selectedCustomerRows.length > 0 ? <span className="rounded-full bg-secondary px-1.5 text-[10px] text-foreground">{selectedCustomerRows.length}</span> : null}
          </Button>
        </div>
      </div>
      {pane === "choose" ? (<>
      <Card className="!p-3">
        <div className="flex flex-wrap gap-3" role="radiogroup" aria-label={messages.customerTargetTitle}>
          <Radio name="customer-target-mode" label={messages.customerTargetAll} value="all" checked={target.mode === "all"} onChange={() => patch({ mode: "all" })} data-testid="promotion-target-mode-all" />
          <Radio name="customer-target-mode" label={messages.customerTargetSelected} value="selected" checked={target.mode === "selected"} onChange={() => patch({ mode: "selected" })} data-testid="promotion-target-mode-selected" />
        </div>
        {target.mode === "selected" ? (
          <p className="mt-2 text-[11px] text-muted">{messages.customerTargetPrecedence}</p>
        ) : <p className="mt-2 text-[11px] text-muted">{messages.customerTargetAll}</p>}
      </Card>
      {target.mode === "selected" ? (
        <>
          <Card className="min-w-0 !p-3">
            <div className="mb-2">
              <h4 className="text-xs font-black text-foreground">{messages.customerTargetIncludeTitle}</h4>
              <p className="text-[11px] text-muted">{messages.customerTargetIncludeHint}</p>
            </div>
            <AppConditionBuilder
              value={target.include}
              onChange={(include) => patch({ include })}
              fields={fields}
              locale={locale}
              testId="promotion-target-include-builder"
              addRuleLabel={messages.customerConditionAddRule}
              addGroupLabel={messages.customerConditionAddGroup}
              removeLabel={messages.customerConditionRemove}
              notLabel={messages.customerConditionNot}
              emptyLabel={messages.customerConditionEmpty}
              allLabel={messages.customerConditionAll}
              anyLabel={messages.customerConditionAny}
              operatorInLabel={messages.customerConditionIn}
              operatorNotInLabel={messages.customerConditionNotIn}
              valueEditors={valueEditors}
            />
            {issue ? <p className="mt-2 text-xs text-danger" role="alert">{messages.customerTargetEmptyInclude}</p> : null}
          </Card>
          <Card className="min-w-0 !p-3">
            <div className="mb-2">
              <h4 className="text-xs font-black text-foreground">{messages.customerTargetExcludeTitle}</h4>
              <p className="text-[11px] text-muted">{messages.customerTargetExcludeHint}</p>
            </div>
            <AppConditionBuilder
              value={target.exclude}
              onChange={(exclude) => patch({ exclude })}
              fields={fields}
              locale={locale}
              testId="promotion-target-exclude-builder"
              addRuleLabel={messages.customerConditionAddRule}
              addGroupLabel={messages.customerConditionAddGroup}
              removeLabel={messages.customerConditionRemove}
              notLabel={messages.customerConditionNot}
              emptyLabel={messages.customerConditionEmpty}
              allLabel={messages.customerConditionAll}
              anyLabel={messages.customerConditionAny}
              operatorInLabel={messages.customerConditionIn}
              operatorNotInLabel={messages.customerConditionNotIn}
              valueEditors={valueEditors}
            />
          </Card>
        </>
      ) : (
        <Card className="!p-3">
          <p className="text-xs text-muted">{fa ? "همهٔ مشتریان به‌صورت صریح انتخاب شده است. برای محدودکردن، «مشتریان منتخب» را انتخاب کنید." : "All customers is explicitly selected. Choose selected customers to narrow the audience."}</p>
        </Card>
      )}
      <p className="text-[11px] text-muted">{fa ? "پاداش‌ها هدف مستقل خود را حفظ می‌کنند؛ این تب فقط مخاطب کمپین را تعیین می‌کند." : "Rewards keep their independent targets; this tab only decides the campaign audience."}</p>
      </>) : (
        <Card className="min-w-0 !p-3">
          <p className="mb-2 text-[11px] text-muted">{messages.customerTableNote}</p>
          <div data-testid="promotion-target-selected-table">
            <AppDataGrid<CustomerTableRow>
              {...selectedCustomersGrid}
              advancedFilterColumns={selectedTableAdvancedFilters}
              rowCountNoun={{ fa: "مشتری", en: "customers" }}
              capabilities={{ search: true, advancedFilter: true, savedViews: false, columnManager: false, csvExport: false, excelExport: false, rowSelection: false }}
            />
          </div>
        </Card>
      )}
    </section>
  );
}


