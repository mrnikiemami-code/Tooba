"use client";

import { useCallback, useEffect, useMemo, useState } from "react";
import type { RuleType } from "react-querybuilder";
import {
  AppConditionBuilder,
  AppGridSelectionDialog,
  AppMultiSelect,
  Button,
  type AppGridSelectionSnapshot,
  Card,
  Select,
  formatJalaliDate,
  type AppConditionField,
  type AppConditionTreeCondition,
  type AppConditionTreeGroup,
  type AppConditionTreeNode,
} from "../../../../design-system";
import type { GridColumnDef, GridServerQuery } from "../../../../design-system/data-grid";
import { queryAdminCustomersGrid, type AdminCustomerRow } from "../../../../features/admin-customers";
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

type CustomerTableRow = AdminCustomerRow;
type CustomerRule = RuleType<string, string, unknown>;
type CustomerBulkSelectionPreview = AppGridSelectionSnapshot & {
  kind: "serverSelectionPreview";
};

function customerColumns(locale: PreviewLocale): GridColumnDef<CustomerTableRow>[] {
  const fa = locale === "fa";
  return [
    { id: "name", header: fa ? "مشتری" : "Customer", accessor: (row) => row.displayName, cell: (row) => <strong>{row.displayName}</strong>, width: 230, minWidth: 180, filterKind: "text", sortable: true, resizable: true },
    { id: "contact", header: fa ? "راه ارتباطی" : "Contact", accessor: (row) => row.contact, width: 160, minWidth: 120, maxWidth: 220, filterKind: "text", sortable: true },
    { id: "orders", header: fa ? "تعداد سفارش" : "Orders", accessor: (row) => row.orderCount, cell: (row) => row.orderCount.toLocaleString(fa ? "fa-IR" : "en-US"), width: 120, minWidth: 95, maxWidth: 150, filterKind: "number", sortable: true },
    { id: "activity", header: fa ? "آخرین فعالیت" : "Last activity", accessor: (row) => row.lastActivityAt ?? "", cell: (row) => row.lastActivityAt ? formatJalaliDate(row.lastActivityAt, fa ? "fa" : "en") : "—", width: 140, minWidth: 110, filterKind: "date", sortable: true },
    { id: "status", header: fa ? "وضعیت" : "Status", accessor: (row) => row.status, width: 110, minWidth: 90, filterKind: "status", enumOptions: [{ value: "Active", label: fa ? "فعال" : "Active" }] },
  ];
}

/** Customer query must remain server-owned; empty, denied and failed results are never replaced by a client-side full-list fallback. */
async function queryCustomers(query: GridServerQuery): Promise<{ rows: CustomerTableRow[]; total: number }> {
  const result = await queryAdminCustomersGrid(query);
  if (result.source === "error") {
    throw new Error(result.message ?? "admin-customer-grid-query-failed");
  }
  if (!Array.isArray(result.page.rows)) {
    throw new Error("admin-customer-grid-rows-invalid");
  }
  const invalidIndex = result.page.rows.findIndex((row) =>
    !row || typeof row.id !== "string" || row.id.trim().length === 0,
  );
  if (invalidIndex >= 0) {
    throw new Error(`admin-customer-grid-row-id-invalid:${invalidIndex}`);
  }
  return { rows: result.page.rows, total: result.page.total };
}

function selectedRows(value: unknown): CustomerTableRow[] {
  if (!Array.isArray(value)) return [];
  return value.flatMap((item): CustomerTableRow[] => {
    if (typeof item === "string" && item.trim()) {
      return [{
        id: item,
        actorUserId: item,
        displayName: item,
        contact: "—",
        orderCount: 0,
        lastActivityAt: null,
        status: "Active",
      }];
    }
    if (!item || typeof item !== "object" || "kind" in item) return [];
    const row = item as Partial<AdminCustomerRow>;
    if (typeof row.id !== "string" || !row.id.trim()) return [];
    return [{
      id: row.id,
      actorUserId: typeof row.actorUserId === "string" && row.actorUserId.trim() ? row.actorUserId : row.id,
      displayName: typeof row.displayName === "string" && row.displayName.trim() ? row.displayName : row.id,
      contact: typeof row.contact === "string" ? row.contact : "—",
      orderCount: typeof row.orderCount === "number" && Number.isFinite(row.orderCount) ? row.orderCount : 0,
      lastActivityAt: typeof row.lastActivityAt === "string" ? row.lastActivityAt : null,
      status: typeof row.status === "string" ? row.status : "Active",
    }];
  });
}

function selectedBulkSelection(value: unknown): CustomerBulkSelectionPreview | null {
  if (!Array.isArray(value)) return null;
  const marker = value.find((item) =>
    item && typeof item === "object" &&
    (item as { kind?: unknown }).kind === "serverSelectionPreview",
  ) as Partial<CustomerBulkSelectionPreview> | undefined;
  if (
    !marker ||
    typeof marker.selectionId !== "string" ||
    typeof marker.selectedCount !== "number" ||
    !marker.query
  ) return null;
  return {
    kind: "serverSelectionPreview",
    selectionId: marker.selectionId,
    selectedCount: marker.selectedCount,
    query: marker.query,
  };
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
  const bulkSelection = useMemo(() => selectedBulkSelection(value), [value]);
  const columns = useMemo(() => customerColumns(locale), [locale]);
  const queryAdapter = useCallback((query: GridServerQuery) => queryCustomers(query), []);
  const [open, setOpen] = useState(false);
  const createPreviewSelection = useCallback(async (_query: GridServerQuery, total: number) => ({
    selectionId: `preview-customer-selection-${Date.now()}`,
    selectedCount: total,
  }), []);
  const allMatchingAction = useMemo(() => ({
    label: fa ? "انتخاب همه نتایج مطابق فیلتر" : "Select all results matching filters",
    resultCountLabel: (count: number) => fa
      ? `${count.toLocaleString(culture)} مشتری مطابق فیلتر پیدا شد`
      : `${count.toLocaleString(culture)} customers match the filters`,
    description: (count: number) => fa
      ? "این عملیات همه نتایج در تمام صفحات را انتخاب می‌کند، نه فقط صفحه فعلی."
      : "This selects matching results across every page, not only the current page.",
    confirmationTitle: fa ? "تأیید انتخاب همه نتایج" : "Confirm selection of all matching results",
    confirmationDescription: (count: number) => fa
      ? `تمام ${count.toLocaleString(culture)} نتیجه مطابق فیلترهای فعلی انتخاب می‌شوند.`
      : `All ${count.toLocaleString(culture)} results matching the current filters will be selected.`,
    confirmLabel: fa ? "بله، همه نتایج انتخاب شود" : "Select all matching results",
    cancelLabel: fa ? "بازگشت" : "Go back",
    processingLabel: fa ? "در حال آماده‌سازی..." : "Preparing selection...",
    completedLabel: (count: number) => fa
      ? `${count.toLocaleString(culture)} نتیجه مطابق فیلتر انتخاب شد`
      : `${count.toLocaleString(culture)} matching results selected`,
    previewOnlyLabel: fa
      ? "این فقط پیش‌نمایش است؛ شناسه‌ای به مرورگر منتقل یا در سرور ذخیره نشده است. اتصال Session سرور پس از تأیید طراحی انجام می‌شود."
      : "Preview only: no IDs were sent to the browser or persisted. Server selection sessions will be connected after design approval.",
    errorLabel: fa ? "پیش‌نمایش انتخاب همه نتایج انجام نشد." : "Could not prepare the all-matching selection preview.",
    clearLabel: fa ? "لغو انتخاب نتایج فیلترشده" : "Clear filtered selection",
    onSelect: createPreviewSelection,
  }), [createPreviewSelection, culture, fa]);

  return (
    <div className="flex min-w-0 flex-wrap items-center justify-between gap-2 rounded-lg bg-secondary/30 p-2">
      <div className="min-w-0">
        <p className="text-sm font-medium">
          {rows.length.toLocaleString(culture)} {fa ? "انتخاب دستی" : "manually selected"}
        </p>
        {bulkSelection ? (
          <p className="mt-1 text-xs text-info">
            {allMatchingAction.completedLabel(bulkSelection.selectedCount)} · {fa ? "پیش‌نمایش" : "preview"}
          </p>
        ) : rows.length === 0 ? (
          <p className="mt-0.5 text-xs text-muted">{fa ? "هنوز مشتری‌ای انتخاب نشده است." : "No customers selected yet."}</p>
        ) : null}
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
        onConfirmSelection={(selection) => {
          const next: unknown[] = [...selection.rows];
          if (selection.allMatching) {
            next.push({
              kind: "serverSelectionPreview",
              selectionId: selection.allMatching.selectionId,
              selectedCount: selection.allMatching.selectedCount,
              query: selection.allMatching.query,
            } satisfies CustomerBulkSelectionPreview);
          }
          onChange(next);
          setOpen(false);
        }}
        title={label}
        description={fa
          ? "جستجوی سریع و پیشرفته، انتخاب در صفحه‌های مختلف و بازبینی انتخاب‌ها در همین پنجره."
          : "Use quick and advanced search, select across pages, and review selections in this dialog."}
        columns={columns}
        queryAdapter={queryAdapter}
        initialSelected={rows}
        initialAllMatchingSelection={bulkSelection}
        locale={locale}
        direction={direction}
        culture={culture}
        gridId="grid.promotion.customer-target"
        testId="promotion-customer-picker"
        allLabel={fa ? "همه مشتریان" : "All customers"}
        selectedLabel={fa ? "انتخاب‌شده‌های دستی" : "Manual selections"}
        confirmLabel={fa ? "تأیید انتخاب" : "Confirm selection"}
        cancelLabel={fa ? "انصراف" : "Cancel"}
        emptyLabel={fa ? "مشتری‌ای به‌صورت دستی انتخاب نشده است." : "No customers selected manually."}
        clearLabel={fa ? "پاک‌کردن همه انتخاب‌ها" : "Clear all selections"}
        rowNoun={{ fa: "مشتری", en: "customers" }}
        pickerOptions={{ pageSize: 20, single: false, searchDebounceMs: 250 }}
        allMatchingAction={allMatchingAction}
      />
    </div>
  );
}

function customerConditionToAppNode(
  condition: PreviewCustomerCondition,
  fallbackId: string,
): AppConditionTreeGroup<CustomerRule> {
  const id = typeof condition.id === "string" && condition.id ? condition.id : fallbackId;
  const operator: "all" | "any" = condition.combinator === "or" ? "any" : "all";
  const children: AppConditionTreeNode<CustomerRule>[] = condition.rules.map((node, index) => {
    if ("rules" in node) {
      return customerConditionToAppNode(node as PreviewCustomerCondition, id + "-group-" + index);
    }
    const rule = node as CustomerRule;
    const ruleId = typeof rule.id === "string" && rule.id ? rule.id : id + "-rule-" + index;
    return {
      kind: "condition",
      id: ruleId,
      value: { ...rule, id: ruleId },
    };
  });

  if (condition.not) {
    const inner = children.length > 1
      ? [{ kind: "group" as const, id: id + "-inner", operator, children }]
      : children;
    return { kind: "group", id, operator: "not", children: inner };
  }
  return { kind: "group", id, operator, children };
}

function customerConditionToAppGroup(condition: PreviewCustomerCondition): AppConditionTreeGroup<CustomerRule> {
  return customerConditionToAppNode(condition, "customer-condition-root");
}

function appConditionNodeToCustomer(node: AppConditionTreeNode<CustomerRule>): CustomerRule | PreviewCustomerCondition {
  if (node.kind === "condition") return node.value;
  return appConditionGroupToCustomer(node);
}

function appConditionGroupToCustomer(group: AppConditionTreeGroup<CustomerRule>): PreviewCustomerCondition {
  if (group.operator === "not") {
    return {
      id: group.id,
      combinator: "and",
      not: true,
      rules: group.children.map(appConditionNodeToCustomer),
    } as PreviewCustomerCondition;
  }

  return {
    id: group.id,
    combinator: group.operator === "any" ? "or" : "and",
    not: false,
    rules: group.children.map(appConditionNodeToCustomer),
  } as PreviewCustomerCondition;
}

function nextCustomerConditionId(root: PreviewCustomerCondition, prefix: string): string {
  const ids = new Set<string>();
  const visit = (group: PreviewCustomerCondition) => {
    if (typeof group.id === "string") ids.add(group.id);
    for (const node of group.rules) {
      if ("rules" in node) visit(node as PreviewCustomerCondition);
      else if (typeof (node as CustomerRule).id === "string") ids.add((node as CustomerRule).id!);
    }
  };
  visit(root);
  let index = 1;
  while (ids.has(prefix + "-" + index)) index += 1;
  return prefix + "-" + index;
}

function CustomerRuleEditor({
  rule,
  fields,
  locale,
  onChange,
}: {
  rule: CustomerRule;
  fields: readonly AppConditionField[];
  locale: PreviewLocale;
  onChange: (rule: CustomerRule) => void;
}) {
  const fa = locale === "fa";
  const field = fields.find((item) => item.name === rule.field);
  if (!field) return <p className="text-xs text-danger">{String(rule.field)}</p>;
  const fieldLabel = fa ? field.labelFa : field.labelEn;
  const value = Array.isArray(rule.value) ? rule.value.map(String) : [];

  return (
    <div className="grid min-w-0 gap-3">
      <label className="grid min-w-0 gap-1 text-sm sm:max-w-xs">
        <span>{fa ? "نحوه تطبیق" : "Matching operator"}</span>
        <Select
          value={rule.operator === "notIn" ? "notIn" : "in"}
          onChange={(event) => onChange({ ...rule, operator: event.target.value })}
        >
          <option value="in">{fa ? "شامل موارد انتخاب‌شده باشد" : "Includes selected values"}</option>
          <option value="notIn">{fa ? "شامل موارد انتخاب‌شده نباشد" : "Excludes selected values"}</option>
        </Select>
      </label>
      {field.valueEditor === "customer-picker" ? (
        <CustomerPicker
          value={rule.value}
          onChange={(next) => onChange({ ...rule, value: next })}
          locale={locale}
          label={fieldLabel}
        />
      ) : field.valueEditor === "multi" ? (
        <AppMultiSelect
          options={(field.options ?? []).map((option) => ({
            value: option.value,
            label: fa ? option.labelFa : option.labelEn,
            searchText: option.labelFa + " " + option.labelEn + " " + option.value,
          }))}
          value={value}
          onChange={(next) => onChange({ ...rule, value: next })}
          label={fieldLabel}
          placeholder={fa ? `انتخاب ${fieldLabel}` : `Select ${fieldLabel}`}
          searchLabel={fa ? "جستجوی مقدار" : "Search values"}
          emptyLabel={fa ? "موردی یافت نشد" : "No results"}
          selectedCountLabel={(count) => fa ? `${count.toLocaleString("fa-IR")} مورد انتخاب‌شده` : `${count.toLocaleString("en-US")} selected`}
          moreSelectedLabel={(count) => fa ? `${count.toLocaleString("fa-IR")} مورد دیگر` : `${count.toLocaleString("en-US")} more`}
          selectedPreviewLimit={4}
          formatCount={(count) => count.toLocaleString(fa ? "fa-IR" : "en-US")}
          testId={"promotion-customer-value-" + field.name}
        />
      ) : null}
    </div>
  );
}

function CustomerConditionTreeEditor({
  value,
  onChange,
  fields,
  locale,
  testId,
  addConditionLabel,
  allowGroups = true,
  allowNegation = true,
  allowOperatorChange = true,
  fixedRootOperator,
}: {
  value: PreviewCustomerCondition;
  onChange: (value: PreviewCustomerCondition) => void;
  fields: readonly AppConditionField[];
  locale: PreviewLocale;
  testId: string;
  addConditionLabel: string;
  allowGroups?: boolean;
  allowNegation?: boolean;
  allowOperatorChange?: boolean;
  fixedRootOperator?: "all" | "any";
}) {
  const fa = locale === "fa";
  const appValue = customerConditionToAppGroup(value);
  const treeValue = fixedRootOperator ? { ...appValue, operator: fixedRootOperator } : appValue;
  const availableFields = fields.filter((field) => !hasCriterion(value, field.name));

  return (
    <AppConditionBuilder<CustomerRule>
      value={treeValue}
      onChange={(next) => {
        const condition = appConditionGroupToCustomer(next);
        onChange(fixedRootOperator
          ? { ...condition, combinator: fixedRootOperator === "any" ? "or" : "and", not: false }
          : condition);
      }}
      locale={locale}
      testId={testId}
      createGroupId={() => nextCustomerConditionId(value, "customer-group")}
      allowGroups={allowGroups}
      allowNegation={allowNegation}
      allowOperatorChange={allowOperatorChange}
      renderConditionLabel={(rule) => {
        const field = fields.find((item) => item.name === rule.field);
        return field ? (fa ? field.labelFa : field.labelEn) : String(rule.field);
      }}
      renderConditionEditor={({ value: rule, onChange: update }) => (
        <CustomerRuleEditor rule={rule} fields={fields} locale={locale} onChange={update} />
      )}
      renderAddCondition={({ onAdd, disabled }) => (
        <label className="grid min-w-0 gap-1 text-sm">
          <span>{addConditionLabel}</span>
          <Select
            value=""
            disabled={disabled || availableFields.length === 0}
            onChange={(event) => {
              const fieldName = event.target.value;
              if (!fieldName || disabled) return;
              const id = nextCustomerConditionId(value, "customer-criterion");
              const rule: CustomerRule = { id, field: fieldName, operator: "in", value: [] };
              const condition: AppConditionTreeCondition<CustomerRule> = {
                kind: "condition",
                id,
                value: rule,
              };
              onAdd(condition);
            }}
            data-testid={testId + "-add-condition"}
          >
            <option value="">
              {availableFields.length === 0
                ? (fa ? "همه گزینه‌ها اضافه شده‌اند" : "All options have been added")
                : (fa ? "نوع انتخاب را انتخاب کنید…" : "Choose a selection type…")}
            </option>
            {availableFields.map((field) => (
              <option key={field.name} value={field.name}>{fa ? field.labelFa : field.labelEn}</option>
            ))}
          </Select>
        </label>
      )}
      labels={{
        all: fa ? "همه این موارد" : "All of these",
        allShort: fa ? "همه" : "All",
        any: fa ? "حداقل یکی از این موارد" : "Any of these",
        anyShort: fa ? "حداقل یکی" : "Any",
        not: fa ? "نتیجه معکوس" : "Inverted result",
        notToggle: fa ? "نتیجه برعکس شود" : "Invert result",
        condition: fa ? "معیار" : "Criterion",
        addGroup: fa ? "افزودن مجموعه" : "Add set",
        removeGroup: fa ? "حذف مجموعه" : "Remove set",
        removeCondition: fa ? "حذف معیار" : "Remove criterion",
        emptyGroupTitle: fa ? "هنوز معیاری اضافه نشده است" : "No criteria added yet",
        emptyGroupHint: fa ? "نوع معیار را انتخاب کنید تا فوراً اضافه شود." : "Choose a criterion to add it immediately.",
        connectorAll: fa ? "و" : "and",
        connectorAny: fa ? "یا" : "or",
        limitReached: fa ? "به سقف تعداد یا عمق معیارها رسیده‌اید." : "The condition count or nesting limit has been reached.",
        itemCount: (count) => count.toLocaleString(fa ? "fa-IR" : "en-US") + (fa ? " مورد" : " items"),
      }}
    />
  );
}

function isGroup(node: PreviewCustomerCondition["rules"][number]): node is PreviewCustomerCondition {
  return "rules" in node;
}

function directRules(condition: PreviewCustomerCondition): CustomerRule[] {
  return condition.rules.flatMap((node) => isGroup(node) ? directRules(node) : [node as CustomerRule]);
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

function countConditionItems(condition: PreviewCustomerCondition): number {
  return condition.rules.reduce((total, node) => {
    if (isGroup(node)) return total + countConditionItems(node);
    const rule = node as CustomerRule;
    const selectedCount = Array.isArray(rule.value)
      ? rule.value.length
      : rule.value == null || rule.value === ""
        ? 0
        : 1;
    return total + Math.max(1, selectedCount);
  }, 0);
}

function hasUnsupportedSimpleCriteria(condition: PreviewCustomerCondition): boolean {
  return directRules(condition).some((rule) =>
    (
      rule.field !== PREVIEW_CUSTOMER_FIELD_NAMES.membershipTier &&
      rule.field !== PREVIEW_CUSTOMER_FIELD_NAMES.customerPartyId &&
      rule.field !== PREVIEW_CUSTOMER_FIELD_NAMES.customerSegment
    ) ||
    rule.operator !== "in" && rule.operator !== "notIn",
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
  const includeRules = directRules(target.include);
  const excludeRules = directRules(target.exclude);
  const legacyComplex =
    target.exclude.not ||
    hasNestedGroups(target.exclude) ||
    hasUnsupportedSimpleCriteria(target.include) ||
    hasUnsupportedSimpleCriteria(target.exclude) ||
    (excludeRules.length > 1 && target.exclude.combinator !== "or");

  const fields = useMemo((): AppConditionField[] => [
    {
      name: PREVIEW_CUSTOMER_FIELD_NAMES.customerPartyId,
      labelFa: "انتخاب مستقیم مشتری",
      labelEn: "Direct customer selection",
      valueEditor: "customer-picker",
    },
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
      name: PREVIEW_CUSTOMER_FIELD_NAMES.customerSegment,
      labelFa: "گروه مشتریان",
      labelEn: "Customer groups",
      valueEditor: "multi",
      options: PREVIEW_CUSTOMER_GROUPS.map((entry) => ({
        value: entry.id,
        labelFa: entry.labels["lang-fa"],
        labelEn: entry.labels["lang-en"],
      })),
    },
  ], []);

  const patch = (next: Partial<PreviewCustomerTarget>) => onChange({ ...target, ...next });
  const [activeTab, setActiveTab] = useState<"include" | "exclude">("include");
  const tabButtons = useRef<Array<HTMLButtonElement | null>>([]);
  const exclusionCount = countConditionItems(target.exclude);
  const incompleteInclude = includeRules.some((rule) => !isComplete(rule));
  const incompleteExclude = excludeRules.some((rule) => !isComplete(rule));

  return (
    <section className="min-w-0 space-y-3" data-testid="promotion-preview-target-customers">
      <div className="space-y-3">
        <div>
          <h3 className="text-sm font-semibold">{messages.customerTargetTitle}</h3>
          <p className="mt-1 text-xs text-muted">
            {fa ? "ابتدا مشخص کنید همه مشتریان مشمول باشند یا مخاطب را به‌صورت پویا تعیین کنید." : "Choose whether all customers are included or define the audience dynamically."}
          </p>
        </div>

        <div className="grid min-w-0 grid-cols-2 gap-2" role="group" aria-label={fa ? "نحوه شمول مشتریان" : "Customer inclusion mode"}>
          <Button
            type="button"
            tone={target.mode === "all" ? "primary" : "secondary"}
            className="min-h-11 px-3 text-sm"
            aria-pressed={target.mode === "all"}
            onClick={() => patch({ mode: "all" })}
            data-testid="promotion-target-mode-all"
          >
            {fa ? "همه مشتریان" : "All customers"}
          </Button>
          <Button
            type="button"
            tone={target.mode === "selected" ? "primary" : "secondary"}
            className="min-h-11 px-3 text-sm"
            aria-pressed={target.mode === "selected"}
            onClick={() => patch({ mode: "selected" })}
            data-testid="promotion-target-mode-dynamic"
          >
            {fa ? "انتخاب پویا" : "Dynamic selection"}
          </Button>
        </div>

        <div
          role="tablist"
          aria-label={fa ? "بخش‌های هدف‌گیری مشتری" : "Customer targeting sections"}
          className="flex min-w-0 flex-wrap gap-2 border-b border-border pb-2"
          onKeyDown={(event) => {
            if (event.key !== "ArrowLeft" && event.key !== "ArrowRight" && event.key !== "Home" && event.key !== "End") return;
            event.preventDefault();
            const next = event.key === "Home"
              ? "include"
              : event.key === "End"
                ? "exclude"
                : activeTab === "include" ? "exclude" : "include";
            setActiveTab(next);
            tabButtons.current[next === "include" ? 0 : 1]?.focus();
          }}
        >
          <button
            ref={(element) => { tabButtons.current[0] = element; }}
            id="promotion-target-tab-include"
            type="button"
            role="tab"
            aria-selected={activeTab === "include"}
            aria-controls="promotion-target-panel-include"
            tabIndex={activeTab === "include" ? 0 : -1}
            onClick={() => setActiveTab("include")}
            className={`inline-flex min-h-11 items-center gap-2 rounded-ds px-4 text-sm font-medium transition-colors ${activeTab === "include" ? "bg-primary text-primary-foreground" : "bg-secondary text-secondary-foreground"}`}
            data-testid="promotion-target-tab-include"
          >
            {fa ? "مشتریان مشمول" : "Included customers"}
          </button>
          <button
            ref={(element) => { tabButtons.current[1] = element; }}
            id="promotion-target-tab-exclude"
            type="button"
            role="tab"
            aria-selected={activeTab === "exclude"}
            aria-controls="promotion-target-panel-exclude"
            tabIndex={activeTab === "exclude" ? 0 : -1}
            onClick={() => setActiveTab("exclude")}
            className={`inline-flex min-h-11 items-center gap-2 rounded-ds px-4 text-sm font-medium transition-colors ${activeTab === "exclude" ? "bg-warning text-white" : exclusionCount > 0 ? "border border-warning/50 bg-warning/10 text-warning" : "bg-secondary text-secondary-foreground"}`}
            data-testid="promotion-target-tab-exclude"
          >
            {fa ? "مشتریان مستثنی" : "Excluded customers"}
            <span className={`rounded-full px-2 py-0.5 text-xs tabular-nums ${activeTab === "exclude" ? "bg-white/20 text-white" : exclusionCount > 0 ? "bg-warning/15 text-warning" : "bg-surface text-muted"}`}>
              {exclusionCount.toLocaleString(fa ? "fa-IR" : "en-US")}
            </span>
          </button>
        </div>

        {activeTab === "include" ? (
          <div
            id="promotion-target-panel-include"
            role="tabpanel"
            aria-labelledby="promotion-target-tab-include"
            className="min-w-0"
          >
            {target.mode === "selected" ? (
              <Card className="min-w-0 !p-3 sm:!p-4">
                <div className="mb-3">
                  <h4 className="text-sm font-semibold">{fa ? "تعریف مخاطب پویا" : "Define a dynamic audience"}</h4>
                  <p className="mt-1 text-xs text-muted">
                    {fa ? "نوع انتخاب را اضافه کنید؛ هر انتخاب در همان سازنده مشترک نمایش داده می‌شود." : "Add a selection type; each selection uses the same shared builder."}
                  </p>
                </div>
                {legacyComplex ? (
                  <div className="rounded-lg border border-warning/40 bg-warning/5 p-3 text-xs text-muted">
                    {fa ? "شرایط ترکیبی قبلی حفظ شده‌اند؛ برای ویرایش آن‌ها از بخش سازگاری پایین صفحه استفاده کنید." : "Legacy combined criteria are preserved; use the compatibility editor below to edit them."}
                  </div>
                ) : (
                  <CustomerConditionTreeEditor
                    value={target.include}
                    onChange={(include) => patch({ include })}
                    fields={fields}
                    locale={locale}
                    testId="promotion-target-include-builder"
                    addConditionLabel={fa ? "نوع انتخاب پویا" : "Dynamic selection type"}
                  />
                )}
                {issue || incompleteInclude ? (
                  <p role="alert" className="mt-2 text-xs text-danger">
                    {fa ? "برای تکمیل مخاطبان، نوع انتخاب و حداقل یک مقدار را مشخص کنید." : "Choose a selection type and at least one value to complete the audience."}
                  </p>
                ) : null}
              </Card>
            ) : (
              <Card className="min-w-0 !p-3 sm:!p-4">
                <p className="text-sm">{fa ? "تمام مشتریان مشمول کمپین هستند؛ مشتریان ثبت‌شده در تب «مشتریان مستثنی» از دریافت تخفیف خارج می‌شوند." : "All customers are included; customers listed in the Excluded customers tab are left out."}</p>
              </Card>
            )}
          </div>
        ) : (
          <div
            id="promotion-target-panel-exclude"
            role="tabpanel"
            aria-labelledby="promotion-target-tab-exclude"
            className="min-w-0"
          >
            <Card className="min-w-0 !p-3 sm:!p-4">
              <div className="mb-3 flex min-w-0 flex-wrap items-center justify-between gap-2">
                <div>
                  <h4 className="text-sm font-semibold">{fa ? "مشتریان مستثنی" : "Excluded customers"}</h4>
                  <p className="mt-1 text-xs text-muted">
                    {fa ? "هر مشتری که با یکی از موارد زیر تطبیق داشته باشد، حتی اگر مشمول باشد، تخفیف نمی‌گیرد." : "Anyone matching an exclusion is left out, even if they match the inclusion criteria."}
                  </p>
                </div>
                <span className="rounded-full bg-warning/10 px-2.5 py-1 text-xs font-semibold tabular-nums text-warning">
                  {exclusionCount.toLocaleString(fa ? "fa-IR" : "en-US")} {fa ? "مورد" : "items"}
                </span>
              </div>
              {legacyComplex ? (
                <p className="text-xs text-muted">{fa ? "استثناهای ترکیبی قبلی در بخش سازگاری پایین صفحه حفظ شده‌اند." : "Legacy combined exclusions are preserved in the compatibility editor below."}</p>
              ) : (
                <CustomerConditionTreeEditor
                  value={target.exclude}
                  onChange={(exclude) => patch({ exclude: { ...exclude, combinator: "or", not: false } })}
                  fields={fields}
                  locale={locale}
                  testId="promotion-target-exclude-builder"
                  addConditionLabel={fa ? "نوع مورد استثنا" : "Exclusion type"}
                  allowGroups={false}
                  allowNegation={false}
                  allowOperatorChange={false}
                  fixedRootOperator="any"
                />
              )}
              {incompleteExclude ? (
                <p className="mt-2 text-xs text-warning">{fa ? "استثنای ناقص هنوز هیچ مشتری‌ای را حذف نمی‌کند." : "An incomplete exclusion does not exclude any customers yet."}</p>
              ) : null}
            </Card>
          </div>
        )}

        {legacyComplex ? (
          <details className="rounded-lg border border-border bg-secondary/20 p-3">
            <summary className="cursor-pointer text-xs font-semibold">{fa ? "ویرایش ساختار ترکیبی قبلی" : "Edit legacy combined criteria"}</summary>
            <div className="mt-3 space-y-3">
              <CustomerConditionTreeEditor
                value={target.include}
                onChange={(include) => patch({ include })}
                fields={fields}
                locale={locale}
                testId="promotion-target-legacy-include"
                addConditionLabel={fa ? "نوع معیار" : "Criterion type"}
              />
              <CustomerConditionTreeEditor
                value={target.exclude}
                onChange={(exclude) => patch({ exclude })}
                fields={fields}
                locale={locale}
                testId="promotion-target-legacy-exclude"
                addConditionLabel={fa ? "نوع معیار" : "Criterion type"}
              />
            </div>
          </details>
        ) : null}

        <p className="text-[11px] text-muted">
          {fa ? "فهرست مشتریان انتخاب‌شده فقط داخل پنجره جدول بازبینی می‌شود؛ در فرم اصلی تگ یا ردیف جداگانه برای هر مشتری نمایش داده نمی‌شود." : "Selected customers are reviewed inside the grid dialog; the main form never renders one tag or row per customer."}
        </p>
      </div>
    </section>
  );
}
