"use client";

import { useMemo, useState, type ComponentType } from "react";
import {
  AppConditionBuilder,
  AppGridSelectionDialog,
  Badge,
  Button,
  Card,
  Radio,
  createClientGridQueryAdapter,
  formatJalaliDate,
  type AppConditionField,
  type AppConditionValueEditorProps,
} from "../../../../design-system";
import type { GridColumnDef } from "../../../../design-system/data-grid";
import { loadAdminCustomers, queryAdminCustomersGrid, type AdminCustomerRow } from "../../../../features/admin-customers";
import {
  PREVIEW_CUSTOMER_GROUPS,
  PREVIEW_MEMBERSHIP_LEVELS,
} from "./preview-fixtures.ts";
import {
  PREVIEW_CUSTOMER_FIELD_NAMES,
  previewEmptyCustomerCondition,
  previewEmptyCustomerTarget,
  previewCustomerTargetIssue,
  type PreviewCustomerTarget,
} from "./preview-model.ts";
import { previewTextFor, type PreviewCampaign, type PreviewLocale } from "./preview-model.ts";
import type { PreviewMessages } from "./preview-i18n.ts";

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

function selectedRows(value: unknown): AdminCustomerRow[] {
  if (!Array.isArray(value)) return [];
  return value.flatMap((item) => {
    if (!item || typeof item !== "object") return [];
    const row = item as Partial<AdminCustomerRow>;
    if (!row.id) return [];
    return [{ id: row.id, actorUserId: row.actorUserId ?? row.id, displayName: row.displayName ?? row.id, contact: row.contact ?? "—", orderCount: row.orderCount ?? 0, lastActivityAt: row.lastActivityAt ?? null, status: row.status ?? "Active" }];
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
  const fa = locale === "fa";
  return (
    <div className="min-w-0 space-y-1">
      <div className="flex min-w-0 flex-wrap gap-1">
        {rows.map((row) => (
          <span key={row.id} className="inline-flex items-center gap-1 rounded-ds border border-border bg-secondary/40 px-2 py-0.5 text-[11px]">
            {row.displayName}
            <button type="button" aria-label={fa ? `حذف ${row.displayName}` : `Remove ${row.displayName}`} onClick={() => onChange(rows.filter((item) => item.id !== row.id))}>×</button>
          </span>
        ))}
        {rows.length === 0 ? <span className="text-[11px] text-muted">{messages.customerPickerEmpty}</span> : null}
      </div>
      <Button type="button" tone="secondary" className="min-h-8 px-2 text-xs" onClick={() => setOpen(true)}>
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
  const target = campaign.targetCustomers ?? previewEmptyCustomerTarget();
  const issue = previewCustomerTargetIssue(target);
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
      <div className="flex flex-wrap items-start justify-between gap-2">
        <div>
          <h3 className="text-sm font-black text-foreground">{messages.customerTargetTitle}</h3>
          <p className="mt-1 text-[11px] text-muted">{messages.customerTargetHint}</p>
        </div>
        <Badge tone="info">{fa ? "منبع واحد در سطح کمپین" : "Single campaign-level source"}</Badge>
      </div>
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
    </section>
  );
}
