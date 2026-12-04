"use client";

import { useCallback, useMemo, useRef, useState, type ComponentType } from "react";
import type { RuleType } from "react-querybuilder";
import {
  AppConditionBuilder,
  AppGridSelectionDialog,
  Button,
  Card,
  SearchableSelect,
  createClientGridQueryAdapter,
  formatJalaliDate,
  type AppConditionField,
  type AppConditionValueEditorProps,
} from "../../../../design-system";
import type { GridColumnDef, GridServerQuery } from "../../../../design-system/data-grid";
import { loadAdminCustomers, queryAdminCustomersGrid, type AdminCustomerRow } from "../../../../features/admin-customers";
import { PREVIEW_CUSTOMER_GROUPS, PREVIEW_MEMBERSHIP_LEVELS } from "./preview-fixtures.ts";
import {
  PREVIEW_CUSTOMER_FIELD_NAMES,
  previewEmptyCustomerTarget,
  previewCustomerTargetIssue,
  type PreviewCustomerTarget,
  type PreviewCustomerCondition,
} from "./preview-model-customers.ts";
import type { PreviewCampaign, PreviewLocale } from "./preview-model.ts";
import type { PreviewMessages } from "./preview-i18n.ts";

type CustomerTableRow = AdminCustomerRow & {
  customerCode: string;
  customerGroup: string;
  membershipTier: string;
};
type CustomerCriterionField = typeof PREVIEW_CUSTOMER_FIELD_NAMES.membershipTier | typeof PREVIEW_CUSTOMER_FIELD_NAMES.customerPartyId;
type CustomerRule = RuleType<string, string, unknown>;
type CriterionBucket = "include" | "exclude";

function stableSeed(id: string): number {
  return [...id].reduce((seed, char) => (seed * 31 + char.charCodeAt(0)) >>> 0, 7);
}

function enrichCustomer(row: AdminCustomerRow): CustomerTableRow {
  const seed = stableSeed(row.id);
  return {
    ...row,
    customerCode: (row as Partial<CustomerTableRow>).customerCode ?? "C-" + (seed % 900000 + 100000).toString(),
    customerGroup: (row as Partial<CustomerTableRow>).customerGroup ?? PREVIEW_CUSTOMER_GROUPS[seed % PREVIEW_CUSTOMER_GROUPS.length]!.id,
    membershipTier: (row as Partial<CustomerTableRow>).membershipTier ?? PREVIEW_MEMBERSHIP_LEVELS[(seed >> 3) % PREVIEW_MEMBERSHIP_LEVELS.length]!.id,
  };
}

function customerColumns(locale: PreviewLocale): GridColumnDef<CustomerTableRow>[] {
  const fa = locale === "fa";
  return [
    { id: "name", header: fa ? "مشتری" : "Customer", accessor: (row) => row.displayName, cell: (row) => <strong>{row.displayName}</strong>, width: 230, minWidth: 180, filterKind: "text", sortable: true, resizable: true },
    { id: "customerCode", header: fa ? "کد مشتری" : "Customer code", accessor: (row) => row.customerCode, width: 145, minWidth: 110, filterKind: "text", sortable: true, resizable: true },
    { id: "contact", header: fa ? "راه ارتباطی" : "Contact", accessor: (row) => row.contact, width: 160, minWidth: 120, maxWidth: 220, filterKind: "text" },
    { id: "orders", header: fa ? "تعداد سفارش" : "Orders", accessor: (row) => row.orderCount, cell: (row) => row.orderCount.toLocaleString(fa ? "fa-IR" : "en-US"), width: 120, minWidth: 95, maxWidth: 150, sortable: true },
    { id: "activity", header: fa ? "آخرین فعالیت" : "Last activity", accessor: (row) => row.lastActivityAt ?? "", cell: (row) => row.lastActivityAt ? formatJalaliDate(row.lastActivityAt, fa ? "fa" : "en") : "—", width: 140, minWidth: 110, sortable: true },
    { id: "membershipTier", header: fa ? "سطح عضویت" : "Membership", accessor: (row) => row.membershipTier, width: 145, minWidth: 110 },
  ];
}

async function queryCustomers(query: GridServerQuery, columns: GridColumnDef<CustomerTableRow>[]) {
  const page = (await queryAdminCustomersGrid(query)).page;
  if (page.rows.length > 0 || page.total > 0) {
    return { ...page, rows: page.rows.map(enrichCustomer) };
  }
  const listed = await loadAdminCustomers();
  if (listed.state === "ok" && listed.data) {
    return createClientGridQueryAdapter(listed.data.map(enrichCustomer), columns)(query);
  }
  return { ...page, rows: [] as CustomerTableRow[] };
}

function selectedRows(value: unknown): CustomerTableRow[] {
  if (!Array.isArray(value)) return [];
  return value.flatMap((item) => {
    if (typeof item === "string" && item.trim()) {
      return [enrichCustomer({
        id: item,
        actorUserId: item,
        displayName: item,
        contact: "—",
        orderCount: 0,
        lastActivityAt: null,
        status: "Active",
      })];
    }
    if (!item || typeof item !== "object") return [];
    const row = item as Partial<AdminCustomerRow>;
    if (!row.id) return [];
    return [enrichCustomer({
      id: row.id,
      actorUserId: row.actorUserId ?? row.id,
      displayName: row.displayName ?? row.id,
      contact: row.contact ?? "—",
      orderCount: row.orderCount ?? 0,
      lastActivityAt: row.lastActivityAt ?? null,
      status: row.status ?? "Active",
    })];
  });
}

function CustomerPicker({
  value,
  onChange,
  locale,
  label,
}: {
  value: unknown;
  onChange: (value: unknown) => void;
  locale: PreviewLocale;
  label: string;
}) {
  const fa = locale === "fa";
  const culture = fa ? "fa-IR" : "en-US";
  const direction = fa ? "rtl" : "ltr";
  const rows = useMemo(() => selectedRows(value), [value]);
  const columns = useMemo(() => customerColumns(locale), [locale]);
  const queryAdapter = useCallback((query: GridServerQuery) => queryCustomers(query, columns), [columns]);
  const [open, setOpen] = useState(false);
  const selectedPageResolver = useCallback(async (selected: readonly CustomerTableRow[]) => selected.map(enrichCustomer), []);

  return (
    <div className="flex min-w-0 flex-wrap items-center justify-between gap-2 rounded-lg bg-secondary/30 p-2">
      <div className="min-w-0">
        <p className="text-sm font-medium">{rows.length.toLocaleString(culture)} {fa ? "مشتری انتخاب‌شده" : "selected customers"}</p>
        {rows.length === 0 ? <p className="mt-0.5 text-xs text-muted">{fa ? "هنوز مشتری‌ای انتخاب نشده است." : "No customers selected yet."}</p> : null}
      </div>
      <Button type="button" tone="secondary" onClick={() => setOpen(true)} data-testid="promotion-customer-open-picker">
        {fa ? "مدیریت انتخاب مشتریان" : "Manage customers"}
      </Button>
      <AppGridSelectionDialog<CustomerTableRow>
        open={open}
        onClose={() => setOpen(false)}
        onConfirm={(next) => {
          onChange([...next]);
          setOpen(false);
        }}
        title={label}
        description={fa ? "جستجو، انتخاب چند مشتری در صفحه‌های مختلف و بازبینی فهرست انتخاب‌شده‌ها در همین پنجره." : "Search, select customers across pages, and review the selected list in this dialog."}
        columns={columns}
        queryAdapter={queryAdapter}
        initialSelected={rows}
        selectedPageResolver={selectedPageResolver}
        locale={locale}
        direction={direction}
        culture={culture}
        gridId="grid.promotion.customer-target"
        testId="promotion-customer-picker"
        allLabel={fa ? "همه مشتریان" : "All customers"}
        selectedLabel={fa ? "انتخاب‌شده‌ها" : "Selected"}
        confirmLabel={fa ? "تأیید انتخاب" : "Confirm selection"}
        cancelLabel={fa ? "انصراف" : "Cancel"}
        emptyLabel={fa ? "مشتری‌ای انتخاب نشده است." : "No customers selected."}
        clearLabel={fa ? "پاک‌کردن انتخاب‌ها" : "Clear selection"}
        rowNoun={{ fa: "مشتری", en: "customers" }}
        pickerOptions={{ pageSize: 20, single: false, searchDebounceMs: 250 }}
      />
    </div>
  );
}

function isGroup(node: PreviewCustomerCondition["rules"][number]): node is PreviewCustomerCondition {
  return "rules" in node;
}

function directRules(condition: PreviewCustomerCondition): CustomerRule[] {
  return condition.rules.filter((node) => !isGroup(node)) as CustomerRule[];
}

function hasNestedGroups(condition: PreviewCustomerCondition): boolean {
  return condition.rules.some(isGroup);
}

function hasCriterion(condition: PreviewCustomerCondition, field: string): boolean {
  return directRules(condition).some((rule) => rule.field === field);
}

function isComplete(rule: CustomerRule): boolean {
  return Array.isArray(rule.value) && rule.value.length > 0;
}

function hasUnsupportedSimpleCriteria(condition: PreviewCustomerCondition): boolean {
  return directRules(condition).some((rule) =>
    (rule.field !== PREVIEW_CUSTOMER_FIELD_NAMES.membershipTier && rule.field !== PREVIEW_CUSTOMER_FIELD_NAMES.customerPartyId) ||
    rule.operator !== "in",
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
  const serial = useRef(0);
  const target = campaign.targetCustomers ?? previewEmptyCustomerTarget();
  const issue = previewCustomerTargetIssue(target);
  const includeRules = directRules(target.include);
  const excludeRules = directRules(target.exclude);
  const legacyComplex =
    target.include.not ||
    target.exclude.not ||
    hasNestedGroups(target.include) ||
    hasNestedGroups(target.exclude) ||
    hasUnsupportedSimpleCriteria(target.include) ||
    hasUnsupportedSimpleCriteria(target.exclude) ||
    (excludeRules.length > 1 && target.exclude.combinator !== "or");

  const fields = useMemo((): AppConditionField[] => [
    {
      name: PREVIEW_CUSTOMER_FIELD_NAMES.membershipTier,
      labelFa: "سطح عضویت",
      labelEn: "Membership level",
      valueEditor: "multi",
      options: PREVIEW_MEMBERSHIP_LEVELS.map((entry) => ({
        value: entry.id,
        labelFa: entry.labels["lang-fa"],
        labelEn: entry.labels["lang-en"],
      })),
    },
    {
      name: PREVIEW_CUSTOMER_FIELD_NAMES.customerPartyId,
      labelFa: "انتخاب مستقیم مشتری",
      labelEn: "Direct customer selection",
      valueEditor: "customer-picker",
    },
  ], []);

  const legacyFields = useMemo((): AppConditionField[] => [
    ...fields,
    {
      name: "customerSegment",
      labelFa: messages.customerFieldGroup,
      labelEn: messages.customerFieldGroup,
      valueEditor: "multi",
      options: PREVIEW_CUSTOMER_GROUPS.map((entry) => ({
        value: entry.id,
        labelFa: entry.labels["lang-fa"],
        labelEn: entry.labels["lang-en"],
      })),
    },
  ], [fields, messages]);

  const DirectEditor = (props: AppConditionValueEditorProps) => (
    <CustomerPicker
      value={props.value}
      onChange={props.onChange}
      locale={locale}
      label={locale === "fa" ? props.field.labelFa : props.field.labelEn}
    />
  );
  const valueEditors = {
    "customer-picker": DirectEditor,
  } as Partial<Record<AppConditionField["valueEditor"], ComponentType<AppConditionValueEditorProps>>>;

  const patch = (next: Partial<PreviewCustomerTarget>) => onChange({ ...target, ...next });
  const nextId = () => {
    serial.current += 1;
    return "customer-criterion-" + serial.current;
  };

  const addCriterion = (bucket: CriterionBucket, field: CustomerCriterionField) => {
    const current = bucket === "include" ? target.include : target.exclude;
    if (hasCriterion(current, field)) {
      if (bucket === "include" && target.mode !== "selected") patch({ mode: "selected" });
      return;
    }
    const rule: CustomerRule = { id: nextId(), field, operator: "in", value: [] };
    const next: PreviewCustomerCondition = {
      ...current,
      combinator: bucket === "include" ? current.combinator : "or",
      not: false,
      rules: [...current.rules, rule],
    };
    if (bucket === "include") patch({ mode: "selected", include: next });
    else patch({ exclude: next });
  };

  const membershipActive = target.mode === "selected" && hasCriterion(target.include, PREVIEW_CUSTOMER_FIELD_NAMES.membershipTier);
  const directActive = target.mode === "selected" && hasCriterion(target.include, PREVIEW_CUSTOMER_FIELD_NAMES.customerPartyId);
  const incompleteInclude = includeRules.some((rule) => !isComplete(rule));
  const incompleteExclude = excludeRules.some((rule) => !isComplete(rule));
  const includeOptions = [
    { value: PREVIEW_CUSTOMER_FIELD_NAMES.membershipTier, label: fa ? "سطح عضویت" : "Membership level", searchText: "membership level سطح عضویت" },
    { value: PREVIEW_CUSTOMER_FIELD_NAMES.customerPartyId, label: fa ? "انتخاب مستقیم مشتری" : "Direct customer selection", searchText: "customer direct انتخاب مستقیم مشتری" },
  ].filter((option) => !hasCriterion(target.include, option.value));
  const excludeOptions = [
    { value: PREVIEW_CUSTOMER_FIELD_NAMES.membershipTier, label: fa ? "سطح عضویت" : "Membership level", searchText: "membership level سطح عضویت" },
    { value: PREVIEW_CUSTOMER_FIELD_NAMES.customerPartyId, label: fa ? "انتخاب مستقیم مشتری" : "Direct customer selection", searchText: "customer direct انتخاب مستقیم مشتری" },
  ].filter((option) => !hasCriterion(target.exclude, option.value));

  const legacyValueEditors = valueEditors;

  return (
    <section className="min-w-0 space-y-3" data-testid="promotion-preview-target-customers">
      <div className="space-y-2">
        <h3 className="text-sm font-semibold">{messages.customerTargetTitle}</h3>
        <div className="grid min-w-0 gap-2 sm:grid-cols-3" role="group" aria-label={messages.customerTargetTitle}>
          <Button
            type="button"
            tone={target.mode === "all" ? "primary" : "secondary"}
            className="min-h-12 justify-start px-3 text-start text-sm"
            aria-pressed={target.mode === "all"}
            onClick={() => patch({ mode: "all" })}
            data-testid="promotion-target-mode-all"
          >
            {fa ? "همه مشتریان" : "All customers"}
          </Button>
          <Button
            type="button"
            tone={membershipActive ? "primary" : "secondary"}
            className="min-h-12 justify-start px-3 text-start text-sm"
            aria-pressed={membershipActive}
            onClick={() => addCriterion("include", PREVIEW_CUSTOMER_FIELD_NAMES.membershipTier)}
            data-testid="promotion-target-mode-membership"
          >
            {fa ? "سطوح عضویت" : "Membership levels"}
          </Button>
          <Button
            type="button"
            tone={directActive ? "primary" : "secondary"}
            className="min-h-12 justify-start px-3 text-start text-sm"
            aria-pressed={directActive}
            onClick={() => addCriterion("include", PREVIEW_CUSTOMER_FIELD_NAMES.customerPartyId)}
            data-testid="promotion-target-mode-direct"
          >
            {fa ? "انتخاب مستقیم" : "Direct selection"}
          </Button>
        </div>
        <p className="text-xs text-muted">
          {fa
            ? "سطوح عضویت و انتخاب مستقیم را می‌توانید با هم ترکیب کنید؛ استثناها همیشه اولویت دارند."
            : "Membership levels and direct selection can be combined; exclusions always take priority."}
        </p>
      </div>

      {target.mode === "selected" ? (
        <Card className="min-w-0 !p-3 sm:!p-4">
          <div className="mb-3">
            <h4 className="text-sm font-semibold">{fa ? "مشتریان مشمول" : "Included customers"}</h4>
            <p className="mt-0.5 text-xs text-muted">{fa ? "همه معیارها یا حداقل یکی از آن‌ها می‌تواند برقرار باشد." : "All criteria, or at least one criterion, can be required."}</p>
          </div>
          {legacyComplex ? (
            <div className="rounded-lg border border-warning/40 bg-warning/5 p-3 text-xs text-muted">
              {fa ? "شرایط ترکیبی قبلی حفظ شده‌اند؛ برای ویرایش آن‌ها از بخش سازگاری پایین صفحه استفاده کنید." : "Legacy combined criteria are preserved; use the compatibility editor below to edit them."}
            </div>
          ) : (
            <>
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
                emptyLabel={fa ? "هنوز معیاری اضافه نشده است." : "No audience criteria added yet."}
                allLabel={fa ? "همه معیارها" : "All criteria"}
                anyLabel={fa ? "حداقل یکی" : "Any criterion"}
                operatorInLabel={fa ? "شامل باشد" : "Includes"}
                operatorNotInLabel={fa ? "شامل نباشد" : "Does not include"}
                valueEditors={valueEditors}
                simpleMode
              />
              <div className="mt-3">
                <SearchableSelect
                  label={fa ? "افزودن معیار" : "Add a criterion"}
                  placeholder={fa ? "نوع معیار را انتخاب کنید…" : "Choose a criterion…"}
                  searchLabel={fa ? "جستجوی معیار" : "Search criteria"}
                  emptyLabel={fa ? "معیار دیگری موجود نیست" : "No other criteria available"}
                  fitViewport
                  value=""
                  options={includeOptions}
                  onChange={(field) => {
                    if (field) addCriterion("include", field as CustomerCriterionField);
                  }}
                />
              </div>
            </>
          )}
          {issue || incompleteInclude ? (
            <p role="alert" className="mt-2 text-xs text-danger">
              {fa ? "برای تکمیل مخاطبان، نوع معیار و حداقل یک مقدار را انتخاب کنید." : "Choose a criterion and at least one value to complete the audience."}
            </p>
          ) : null}
        </Card>
      ) : (
        <Card className="!p-3">
          <p className="text-sm">{fa ? "تمام مشتریان مشمول کمپین هستند؛ فقط مشتریان بخش استثنا از دریافت تخفیف خارج می‌شوند." : "All customers are included; only customers listed under exclusions are left out."}</p>
        </Card>
      )}

      <Card className="min-w-0 !p-3 sm:!p-4">
        <div className="mb-3 flex min-w-0 flex-wrap items-center justify-between gap-2">
          <div>
            <h4 className="text-sm font-semibold">{fa ? "مشتریان مستثنا" : "Excluded customers"}</h4>
            <p className="mt-0.5 text-xs text-muted">
              {fa ? "هر مشتری که با یکی از موارد زیر تطبیق داشته باشد، حتی در صورت شمول، تخفیف نمی‌گیرد." : "Anyone matching an exclusion is left out, even if they match the inclusion criteria."}
            </p>
          </div>
          <span className="rounded-full bg-secondary px-2 py-1 text-xs tabular-nums">{excludeRules.length.toLocaleString(fa ? "fa-IR" : "en-US")}</span>
        </div>
        {legacyComplex ? (
          <p className="text-xs text-muted">{fa ? "استثناهای قبلی در بخش سازگاری حفظ شده‌اند." : "Legacy exclusions are preserved in the compatibility editor."}</p>
        ) : (
          <>
            <AppConditionBuilder
              value={{ ...target.exclude, combinator: "or", not: false }}
              onChange={(exclude) => patch({ exclude: { ...exclude, combinator: "or", not: false } })}
              fields={fields}
              locale={locale}
              testId="promotion-target-exclude-builder"
              addRuleLabel={messages.customerConditionAddRule}
              addGroupLabel={messages.customerConditionAddGroup}
              removeLabel={messages.customerConditionRemove}
              notLabel={messages.customerConditionNot}
              emptyLabel={fa ? "هنوز استثنایی تعریف نشده است." : "No exclusions added yet."}
              allLabel={fa ? "همه موارد" : "All"}
              anyLabel={fa ? "هر مورد" : "Any"}
              operatorInLabel={fa ? "جزو این موارد باشد" : "Matches these values"}
              operatorNotInLabel={fa ? "جزو این موارد نباشد" : "Does not match these values"}
              valueEditors={valueEditors}
              simpleMode
              hideCombinator
            />
            <div className="mt-3">
              <SearchableSelect
                label={fa ? "افزودن استثنا" : "Add an exclusion"}
                placeholder={fa ? "نوع استثنا را انتخاب کنید…" : "Choose an exclusion…"}
                searchLabel={fa ? "جستجوی استثنا" : "Search exclusions"}
                emptyLabel={fa ? "استثنای دیگری موجود نیست" : "No other exclusions available"}
                fitViewport
                value=""
                options={excludeOptions}
                onChange={(field) => {
                  if (field) addCriterion("exclude", field as CustomerCriterionField);
                }}
              />
            </div>
          </>
        )}
        {incompleteExclude ? (
          <p className="mt-2 text-xs text-warning">{fa ? "استثنای ناقص هنوز هیچ مشتری‌ای را حذف نمی‌کند." : "An incomplete exclusion does not exclude any customers yet."}</p>
        ) : null}
      </Card>

      {legacyComplex ? (
        <details className="rounded-lg border border-border bg-secondary/20 p-3">
          <summary className="cursor-pointer text-xs font-semibold">{fa ? "ویرایش ساختار ترکیبی قبلی" : "Edit legacy combined criteria"}</summary>
          <div className="mt-3 space-y-3">
            <AppConditionBuilder
              value={target.include}
              onChange={(include) => patch({ include })}
              fields={legacyFields}
              locale={locale}
              testId="promotion-target-legacy-include"
              addRuleLabel={messages.customerConditionAddRule}
              addGroupLabel={messages.customerConditionAddGroup}
              removeLabel={messages.customerConditionRemove}
              notLabel={messages.customerConditionNot}
              emptyLabel={messages.customerConditionEmpty}
              allLabel={messages.customerConditionAll}
              anyLabel={messages.customerConditionAny}
              operatorInLabel={messages.customerConditionIn}
              operatorNotInLabel={messages.customerConditionNotIn}
              valueEditors={legacyValueEditors}
            />
            <AppConditionBuilder
              value={target.exclude}
              onChange={(exclude) => patch({ exclude })}
              fields={legacyFields}
              locale={locale}
              testId="promotion-target-legacy-exclude"
              addRuleLabel={messages.customerConditionAddRule}
              addGroupLabel={messages.customerConditionAddGroup}
              removeLabel={messages.customerConditionRemove}
              notLabel={messages.customerConditionNot}
              emptyLabel={messages.customerConditionEmpty}
              allLabel={messages.customerConditionAll}
              anyLabel={messages.customerConditionAny}
              operatorInLabel={messages.customerConditionIn}
              operatorNotInLabel={messages.customerConditionNotIn}
              valueEditors={legacyValueEditors}
            />
          </div>
        </details>
      ) : null}

      <p className="text-[11px] text-muted">
        {fa ? "فهرست مشتریان انتخاب‌شده فقط داخل پنجره جدول بازبینی می‌شود؛ در فرم اصلی تگ یا ردیف جداگانه نمایش داده نمی‌شود." : "Selected customers are reviewed inside the grid dialog; the main form never renders one tag or row per customer."}
      </p>
    </section>
  );
}
