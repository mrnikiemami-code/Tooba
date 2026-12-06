"use client";

import { useCallback, useEffect, useMemo, useState, type KeyboardEvent as ReactKeyboardEvent } from "react";
import type { RuleType } from "react-querybuilder";
import {
  AppConditionBuilder,
  AppGridSelectionDialog,
  AppMultiSelect,
  Button,
  type AppGridSelectionFilterSnapshot,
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
  previewCustomerConditionSelectedCount,
  previewCustomerConditionHasCriteria,
  type PreviewCustomerTarget,
  type PreviewCustomerCondition,
} from "./preview-model-customers.ts";
import { previewLanguageById, previewLocaleLanguageId, type PreviewCampaign, type PreviewLocale } from "./preview-model.ts";
import { useRegistryLocale } from "../../../../lib/i18n/locale-context";
import { promotionReferenceMessagesFor } from "../../../../lib/i18n/messages.ts";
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
    !marker.filterSnapshot
  ) return null;
  return {
    kind: "serverSelectionPreview",
    selectionId: marker.selectionId,
    selectedCount: marker.selectedCount,
    filterSnapshot: marker.filterSnapshot,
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
  const createPreviewSelection = useCallback(async (_filterSnapshot: AppGridSelectionFilterSnapshot, total: number) => ({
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
              filterSnapshot: selection.allMatching.filterSnapshot,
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
        invalidInitialSelectionLabel={(count) => fa ? `${count.toLocaleString(culture)} ردیف نامعتبر به‌دلیل نداشتن شناسه پایدار نادیده گرفته شد.` : `${count.toLocaleString(culture)} invalid rows without a stable ID were ignored.`}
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
  const registry = useRegistryLocale();
  const metadata = registry.available ? registry.locale : previewLanguageById(previewLocaleLanguageId(locale));
  const referenceCopy = promotionReferenceMessagesFor(metadata.culture);
  const formatCount = new Intl.NumberFormat(metadata.culture);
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
        <div className="min-w-0 w-full sm:max-w-sm" dir={metadata.direction} lang={metadata.culture}>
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
          selectedCountLabel={(count) => `${formatCount.format(count)}${referenceCopy.refSelectedSuffix}`}
          filterLabels={{ all: referenceCopy.refAll, selected: referenceCopy.refSelected }}
          bulkLabels={{ selectAll: referenceCopy.refSelectAll, deselectAll: referenceCopy.refDeselectAll, selectVisible: referenceCopy.refSelectVisible, deselectVisible: referenceCopy.refDeselectVisible }}
          testId={"promotion-customer-value-" + field.name}
        />
        </div>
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
  const culture = fa ? "fa-IR" : "en-US";
  const target = campaign.targetCustomers ?? previewEmptyCustomerTarget();
  const issue = previewCustomerTargetIssue(target);
  const includeRules = directRules(target.include);
  const excludeRules = directRules(target.exclude);
  // Keep legacy structures visible in the panel that owns them. An old exclusion
  // must never cause the include editor to disappear or reappear below another tab.
  const legacyIncludeComplex = hasUnsupportedSimpleCriteria(target.include);
  const legacyExcludeComplex =
    target.exclude.not ||
    hasNestedGroups(target.exclude) ||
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
  const [activePanel, setActivePanel] = useState<"all" | "dynamic" | "exclude">(
    () => target.mode === "selected" ? "dynamic" : "all",
  );

  const selectPanel = (panel: typeof activePanel) => {
    if (panel === "all") patch({ mode: "all" });
    else if (panel === "dynamic") patch({ mode: "selected" });
    // Exclusions are an independent panel and never change the inclusion mode.
    setActivePanel(panel);
  };

  const handlePanelKeyDown = (event: ReactKeyboardEvent<HTMLButtonElement>, current: typeof activePanel) => {
    const order = ["all", "dynamic", "exclude"] as const;
    const currentIndex = order.indexOf(current);
    let nextIndex = currentIndex;

    if (event.key === "Home") nextIndex = 0;
    else if (event.key === "End") nextIndex = order.length - 1;
    else if (event.key === "ArrowRight") {
      nextIndex = (currentIndex + (fa ? -1 : 1) + order.length) % order.length;
    } else if (event.key === "ArrowLeft") {
      nextIndex = (currentIndex + (fa ? 1 : -1) + order.length) % order.length;
    } else return;

    event.preventDefault();
    const nextPanel = order[nextIndex]!;
    selectPanel(nextPanel);
    document.getElementById(`promotion-target-tab-${nextPanel}`)?.focus();
  };

  useEffect(() => {
    if (activePanel === "exclude") return;
    setActivePanel(target.mode === "selected" ? "dynamic" : "all");
  }, [activePanel, target.mode]);

  const exclusionCount = previewCustomerConditionSelectedCount(target.exclude);
  const hasExclusionCriteria = previewCustomerConditionHasCriteria(target.exclude);
  const incompleteInclude = includeRules.some((rule) => !isComplete(rule));
  const incompleteExclude = excludeRules.some((rule) => !isComplete(rule));

  return (
    <section className="min-w-0 space-y-3" data-testid="promotion-preview-target-customers">
      <div className="space-y-3">
        <div>
          <h3 className="text-sm font-semibold">{messages.customerTargetTitle}</h3>
          <p className="mt-1 text-xs text-muted">
            {fa
              ? "مشتریان مشمول و مستثنی را از همین بخش مدیریت کنید."
              : "Manage included and excluded customers from this single section."}
          </p>
        </div>

        <div
          className="grid min-w-0 grid-cols-3 gap-1 sm:gap-2"
          role="tablist"
          aria-orientation="horizontal"
          aria-label={fa ? "هدف‌گیری مشتریان" : "Customer targeting"}
        >
          <Button
            id="promotion-target-tab-all"
            type="button"
            role="tab"
            tone={activePanel === "all" ? "primary" : "secondary"}
            className="min-h-11 min-w-0 w-full gap-1 whitespace-normal px-1 text-xs leading-5 sm:gap-2 sm:px-3 sm:text-sm"
            aria-selected={activePanel === "all"}
            aria-controls="promotion-target-panel-all"
            tabIndex={activePanel === "all" ? 0 : -1}
            onClick={() => selectPanel("all")}
            onKeyDown={(event) => handlePanelKeyDown(event, "all")}
            data-testid="promotion-target-mode-all"
          >
            {fa ? "همه مشتریان" : "All customers"}
          </Button>
          <Button
            id="promotion-target-tab-dynamic"
            type="button"
            role="tab"
            tone={activePanel === "dynamic" ? "primary" : "secondary"}
            className="min-h-11 min-w-0 w-full gap-1 whitespace-normal px-1 text-xs leading-5 sm:gap-2 sm:px-3 sm:text-sm"
            aria-selected={activePanel === "dynamic"}
            aria-controls="promotion-target-panel-dynamic"
            tabIndex={activePanel === "dynamic" ? 0 : -1}
            onClick={() => selectPanel("dynamic")}
            onKeyDown={(event) => handlePanelKeyDown(event, "dynamic")}
            data-testid="promotion-target-mode-dynamic"
          >
            {fa ? "انتخاب پویا" : "Dynamic selection"}
          </Button>
          <Button
            id="promotion-target-tab-exclude"
            type="button"
            role="tab"
            tone={activePanel === "exclude" || hasExclusionCriteria ? "warning" : "secondary"}
            className="min-h-11 min-w-0 w-full gap-1 whitespace-normal px-1 text-xs leading-5 sm:gap-2 sm:px-3 sm:text-sm"
            aria-selected={activePanel === "exclude"}
            aria-controls="promotion-target-panel-exclude"
            tabIndex={activePanel === "exclude" ? 0 : -1}
            onClick={() => selectPanel("exclude")}
            onKeyDown={(event) => handlePanelKeyDown(event, "exclude")}
            data-testid="promotion-target-mode-exclude"
          >
            <span className="min-w-0">{fa ? "مشتریان مستثنی" : "Excluded customers"}</span>
            <span className={`shrink-0 rounded-full px-2 py-0.5 text-xs tabular-nums ${activePanel === "exclude" ? "bg-white/20 text-white" : hasExclusionCriteria ? "bg-warning/15 text-warning" : "bg-surface text-muted"}`}>
              {exclusionCount.toLocaleString(culture)}
            </span>
          </Button>
        </div>

        {activePanel === "all" ? (
          <div
            id="promotion-target-panel-all"
            role="tabpanel"
            aria-labelledby="promotion-target-tab-all"
            tabIndex={0}
            aria-label={fa ? "همه مشتریان" : "All customers"}
            className="min-w-0"
          >
            <Card className="min-w-0 !p-3 sm:!p-4">
              <p className="text-sm">
                {fa
                  ? "تمام مشتریان در محدوده مجاز کمپین مشمول هستند؛ هر مشتری ثبت‌شده در «مشتریان مستثنی» از دریافت تخفیف خارج می‌شود."
                  : "All customers in the campaign's authorized scope are included; anyone matching an exclusion is still left out."}
              </p>
            </Card>
          </div>
        ) : activePanel === "dynamic" ? (
          <div
            id="promotion-target-panel-dynamic"
            role="tabpanel"
            aria-labelledby="promotion-target-tab-dynamic"
            tabIndex={0}
            aria-label={fa ? "انتخاب پویا" : "Dynamic selection"}
            className="min-w-0"
          >
            <Card className="min-w-0 !p-3 sm:!p-4">
              <div className="mb-3">
                <h4 className="text-sm font-semibold">{fa ? "تعریف مخاطب پویا" : "Define a dynamic audience"}</h4>
                <p className="mt-1 text-xs text-muted">
                  {fa
                    ? "نوع انتخاب را اضافه کنید؛ انتخاب مستقیم، سطح عضویت و گروه مشتریان از سازنده مشترک استفاده می‌کنند."
                    : "Add a selection type; direct customers, membership levels and customer groups use the shared builder."}
                </p>
              </div>
              {legacyIncludeComplex ? (
                <p className="mb-3 rounded-lg border border-warning/40 bg-warning/5 p-3 text-xs text-muted" role="note">
                  {fa
                    ? "برخی معیارهای قدیمی حفظ شده‌اند؛ ویرایش آن‌ها فقط در همین بخش انجام می‌شود."
                    : "Some legacy criteria are preserved; edit them only in this inclusion panel."}
                </p>
              ) : null}
              <CustomerConditionTreeEditor
                value={target.include}
                onChange={(include) => patch({ include })}
                fields={fields}
                locale={locale}
                testId="promotion-target-include-builder"
                addConditionLabel={fa ? "نوع انتخاب پویا" : "Dynamic selection type"}
              />
              {issue || incompleteInclude ? (
                <p role="alert" className="mt-2 text-xs text-danger">
                  {fa
                    ? "برای تکمیل مخاطبان، نوع انتخاب و حداقل یک مقدار را مشخص کنید."
                    : "Choose a selection type and at least one value to complete the audience."}
                </p>
              ) : null}
            </Card>
          </div>
        ) : (
          <div
            id="promotion-target-panel-exclude"
            role="tabpanel"
            aria-labelledby="promotion-target-tab-exclude"
            tabIndex={0}
            aria-label={fa ? "مشتریان مستثنی" : "Excluded customers"}
            className="min-w-0"
          >
            <Card className="min-w-0 !p-3 sm:!p-4">
              <div className="mb-3 flex min-w-0 flex-wrap items-center justify-between gap-2">
                <div>
                  <h4 className="text-sm font-semibold">{fa ? "مشتریان مستثنی" : "Excluded customers"}</h4>
                  <p className="mt-1 text-xs text-muted">
                    {fa
                      ? "هر مشتری که با یکی از موارد زیر تطبیق داشته باشد، حتی اگر مشمول باشد، تخفیف نمی‌گیرد."
                      : "Anyone matching an exclusion is left out, even if they match the inclusion criteria."}
                  </p>
                </div>
                <span className="rounded-full bg-warning/10 px-2.5 py-1 text-xs font-semibold tabular-nums text-warning">
                  {exclusionCount.toLocaleString(culture)} {fa ? "مورد انتخاب‌شده" : "selected"}
                </span>
              </div>
              {legacyExcludeComplex ? (
                <p className="mb-3 rounded-lg border border-warning/40 bg-warning/5 p-3 text-xs text-muted" role="note">
                  {fa
                    ? "ساختار قدیمی استثنا حفظ شده است؛ ویرایش و بازبینی آن فقط در همین تب انجام می‌شود."
                    : "The legacy exclusion structure is preserved; review and edit it only in this exclusion tab."}
                </p>
              ) : null}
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
              {incompleteExclude ? (
                <p className="mt-2 text-xs text-warning">
                  {fa
                    ? "استثنای ناقص ثبت شده است؛ تا زمان انتخاب مقدار، هیچ مشتری‌ای حذف نمی‌شود."
                    : "An incomplete exclusion has been authored; no customers are excluded until a value is selected."}
                </p>
              ) : null}
            </Card>
          </div>
        )}

        <p className="text-[11px] text-muted">
          {fa
            ? "فهرست مشتریان انتخاب‌شده فقط داخل پنجره جدول بازبینی می‌شود؛ در فرم اصلی تگ یا ردیف جداگانه برای هر مشتری نمایش داده نمی‌شود."
            : "Selected customers are reviewed inside the grid dialog; the main form never renders one tag or row per customer."}
        </p>
      </div>
    </section>
  );
}


