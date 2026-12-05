"use client";

import { useCallback, useMemo, useRef, useState } from "react";
import type { RuleType } from "react-querybuilder";
import {
  AppConditionBuilder,
  AppGridSelectionDialog,
  AppMultiSelect,
  Button,
  Card,
  Select,
  createClientGridQueryAdapter,
  formatJalaliDate,
  type AppConditionField,
  type AppConditionTreeCondition,
  type AppConditionTreeGroup,
  type AppConditionTreeNode,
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
type CustomerCriterionField =
  | typeof PREVIEW_CUSTOMER_FIELD_NAMES.membershipTier
  | typeof PREVIEW_CUSTOMER_FIELD_NAMES.customerPartyId
  | typeof PREVIEW_CUSTOMER_FIELD_NAMES.customerSegment;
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
          placeholder={fa ? "انتخاب مقادیر" : "Select values"}
          searchLabel={fa ? "جستجوی مقدار" : "Search values"}
          emptyLabel={fa ? "موردی یافت نشد" : "No results"}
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
  const serial = useRef(0);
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
