"use client";

import { useApprovedCatalog } from "./catalog-context.tsx";
import { useCallback, useEffect, useMemo, useState, type KeyboardEvent as ReactKeyboardEvent } from "react";
import type { RuleType } from "react-querybuilder";
import {
  AppConditionBuilder,
  AppConditionOperator,
  AppGridSelectionDialog,
  AppMultiSelect,
  Button,
  type AppGridSelectionFilterSnapshot,
  type AppGridSelectionSnapshot,
  Card,
  Select,
  type AppConditionField,
  type AppConditionTreeCondition,
  type AppConditionTreeGroup,
  type AppConditionTreeNode,
} from "../../../design-system";
import type { GridColumnDef, GridServerQuery } from "../../../design-system/data-grid";
import { queryCustomerSelectionPage, type AdminCustomerRow } from "../../admin-customers";
import {
  PREVIEW_CUSTOMER_FIELD_NAMES,
  previewEmptyCustomerTarget,
  previewCustomerTargetIssue,
  previewCustomerConditionSelectedCount,
  previewCustomerConditionHasCriteria,
  type PreviewCustomerTarget,
  type PreviewCustomerCondition,
} from "./preview-model-customers.ts";
import type { PreviewCampaign, PreviewLocale } from "./preview-model.ts";
import { customerFixtureLabel, useCustomerTargetPresentation } from "./preview-customer-presentation.ts";
import { customerTargetText } from "../../../lib/i18n/promotion-customer-messages.ts";
import { promotionReferenceMessagesFor } from "../../../lib/i18n/messages.ts";
import type { PreviewMessages } from "./preview-i18n.ts";
import {
  createDraftCustomerSelectionReference,
  OperationalCustomerPicker,
  useOperationalCustomerPickerContext,
  type OperationalCustomerPickerContext,
} from "./preview-operational-customer-picker.tsx";
import { directCustomerCriterionId } from "../operational/preview-customer-mapper.ts";
import {
  isOperationalCustomerSelectionReference,
  parseCustomerSelectionReference,
  type CustomerSelectionSide,
} from "./preview-customer-selection-reference.ts";

type CustomerTableRow = AdminCustomerRow;
type CustomerRule = RuleType<string, string, unknown>;
type CustomerBulkSelectionPreview = AppGridSelectionSnapshot & {
  kind: "serverSelectionPreview";
};

function customerColumns(presentation: ReturnType<typeof useCustomerTargetPresentation>): GridColumnDef<CustomerTableRow>[] {
  const { copy, culture, calendar } = presentation;
  return [
    { id: "name", header: copy.customer, accessor: (row) => row.displayName, cell: (row) => <strong>{row.displayName}</strong>, width: 230, minWidth: 180, filterKind: "text", sortable: true, resizable: true },
    { id: "contact", header: copy.contact, accessor: (row) => row.contact, width: 160, minWidth: 120, maxWidth: 220, filterKind: "text", sortable: true },
    { id: "orders", header: copy.orders, accessor: (row) => row.orderCount, cell: (row) => row.orderCount.toLocaleString(culture), width: 120, minWidth: 95, maxWidth: 150, filterKind: "number", sortable: true },
    { id: "activity", header: copy.lastActivity, accessor: (row) => row.lastActivityAt ?? "", cell: (row) => row.lastActivityAt ? new Intl.DateTimeFormat(culture, { calendar: calendar === "jalali" ? "persian" : "gregory", dateStyle: "medium" }).format(new Date(row.lastActivityAt)) : "—", width: 140, minWidth: 110, filterKind: "date", sortable: true },
    { id: "status", header: copy.status, accessor: (row) => row.status, cell: (row) => row.status === "Active" ? copy.active : row.status, width: 110, minWidth: 90, filterKind: "status", enumOptions: [{ value: "Active", label: copy.active }] },
  ];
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
  const { operational } = useApprovedCatalog();
  const presentation = useCustomerTargetPresentation(locale);
  const { copy, culture, direction, resourceLocale } = presentation;
  const bulkLabel = operational ? copy.operationalMatchOnSave : copy.preview;
  const rows = useMemo(() => selectedRows(value), [value]);
  const bulkSelection = useMemo(() => selectedBulkSelection(value), [value]);
  const columns = useMemo(() => customerColumns(presentation), [presentation]);
  const queryAdapter = useCallback((query: GridServerQuery) => queryCustomerSelectionPage(query), []);
  const [open, setOpen] = useState(false);
  const createPreviewSelection = useCallback(async (_filterSnapshot: AppGridSelectionFilterSnapshot, total: number) => ({
    selectionId: `preview-customer-selection-${Date.now()}`,
    selectedCount: total,
  }), []);
  const allMatchingAction = useMemo(() => ({
    label: copy.selectAllResultsMatchingFilters,
    resultCountLabel: (count: number) => customerTargetText(copy.valueCustomersMatchTheFilters, count.toLocaleString(culture)),
    description: () => copy.thisSelectsMatchingResultsAcross,
    confirmationTitle: copy.confirmSelectionOfAllMatching,
    confirmationDescription: (count: number) => customerTargetText(copy.allValueResultsMatchingThe, count.toLocaleString(culture)),
    confirmLabel: copy.selectAllMatchingResults,
    cancelLabel: copy.goBack,
    processingLabel: copy.preparingSelection,
    completedLabel: (count: number) => customerTargetText(copy.valueMatchingResultsSelected, count.toLocaleString(culture)),
    previewOnlyLabel: operational ? copy.operationalSelectionOnSave : copy.previewOnlyNoIdsWere,
    errorLabel: copy.couldNotPrepareTheAll,
    clearLabel: copy.clearFilteredSelection,
    onSelect: createPreviewSelection,
  }), [createPreviewSelection, culture, copy, operational]);

  return (
    <div className="flex min-w-0 flex-wrap items-center justify-between gap-2 rounded-lg bg-secondary/30 p-2">
      <div className="min-w-0">
        <p className="text-sm font-medium">
          {rows.length.toLocaleString(culture)} {copy.manuallySelected}
        </p>
        {bulkSelection ? (
          <p className="mt-1 text-xs text-info">
            {allMatchingAction.completedLabel(bulkSelection.selectedCount)} · {bulkLabel}
          </p>
        ) : rows.length === 0 ? (
          <p className="mt-0.5 text-xs text-muted">{copy.noCustomersSelectedYet}</p>
        ) : null}
      </div>
      <Button type="button" tone="secondary" onClick={() => setOpen(true)} data-testid="promotion-customer-open-picker">
        {copy.manageCustomers}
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
        description={copy.useQuickAndAdvancedSearch}
        columns={columns}
        queryAdapter={queryAdapter}
        initialSelected={rows}
        initialAllMatchingSelection={bulkSelection}
        locale={resourceLocale}
        direction={direction}
        culture={culture}
        gridId="grid.promotion.customer-target"
        testId="promotion-customer-picker"
        allLabel={copy.allCustomers}
        selectedLabel={copy.manualSelections}
        confirmLabel={copy.confirmSelection}
        cancelLabel={copy.cancel}
        emptyLabel={copy.noCustomersSelectedManually}
        invalidInitialSelectionLabel={(count) => customerTargetText(copy.valueInvalidRowsWithoutA, count.toLocaleString(culture))}
        clearLabel={copy.clearAllSelections}
        rowNoun={{ fa: copy.customerRowNoun, en: copy.customerRowNoun }}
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
  side,
  operational,
  operationalContext,
  onChange,
}: {
  rule: CustomerRule;
  fields: readonly AppConditionField[];
  locale: PreviewLocale;
  side: CustomerSelectionSide;
  operational: boolean;
  operationalContext: OperationalCustomerPickerContext | null;
  onChange: (rule: CustomerRule) => void;
}) {
  const { PREVIEW_MEMBERSHIP_LEVELS, PREVIEW_CUSTOMER_GROUPS } = useApprovedCatalog();
  const { copy, metadata } = useCustomerTargetPresentation(locale);
  const referenceCopy = promotionReferenceMessagesFor(metadata.culture);
  const formatCount = new Intl.NumberFormat(metadata.culture);
  const field = fields.find((item) => item.name === rule.field);
  if (!field) return <p className="text-xs text-danger">{String(rule.field)}</p>;
  const fieldLabel = field.labelEn;
  const value = Array.isArray(rule.value) ? rule.value.map(String) : [];

  return (
    <div className="grid min-w-0 gap-3">
      {field.valueEditor === "customer-picker" ? (operational ? (
        <OperationalCustomerPicker
          context={operationalContext}
          side={side}
          ruleId={String(rule.id ?? "")}
          criterionId={directCustomerCriterionId(String(rule.id ?? ""), side)}
          value={rule.value}
          onChange={(next) => onChange({ ...rule, value: next })}
          locale={locale}
          label={fieldLabel}
        />
      ) : (
        <CustomerPicker
          value={rule.value}
          onChange={(next) => onChange({ ...rule, value: next })}
          locale={locale}
          label={fieldLabel}
        />
      )) : field.valueEditor === "multi" ? (
        <div className="min-w-0 w-full sm:max-w-sm" dir={metadata.direction} lang={metadata.culture}>
        <AppMultiSelect
          options={(field.options ?? []).map((option) => ({
            value: option.value,
            label: option.labelEn,
            searchText: [option.labelEn, option.value, ...Object.values([...PREVIEW_MEMBERSHIP_LEVELS, ...PREVIEW_CUSTOMER_GROUPS].find(entry => entry.id === option.value)?.labels ?? {})].join(" "),
          }))}
          value={value}
          onChange={(next) => onChange({ ...rule, value: next })}
          label={fieldLabel}
          placeholder={customerTargetText(copy.selectValue, fieldLabel)}
          searchLabel={copy.searchValues}
          emptyLabel={copy.noResults}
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
  side,
  operational,
  operationalContext,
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
  side: CustomerSelectionSide;
  operational: boolean;
  operationalContext: OperationalCustomerPickerContext | null;
  addConditionLabel: string;
  allowGroups?: boolean;
  allowNegation?: boolean;
  allowOperatorChange?: boolean;
  fixedRootOperator?: "all" | "any";
}) {
  const { copy, culture, direction, resourceLocale } = useCustomerTargetPresentation(locale);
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
      locale={resourceLocale}
      culture={culture}
      direction={direction}
      testId={testId}
      createGroupId={() => nextCustomerConditionId(value, "customer-group")}
      allowGroups={allowGroups}
      allowNegation={allowNegation}
      allowOperatorChange={allowOperatorChange}
      renderConditionLabel={(rule) => {
        const field = fields.find((item) => item.name === rule.field);
        return field ? (field.labelEn) : String(rule.field);
      }}
      renderConditionOperator={({ value: rule, onChange: update, disabled }) => fields.some(field => field.name === rule.field) ? (
        <AppConditionOperator<"in" | "notIn"> label={copy.matchingOperator} value={rule.operator === "notIn" ? "notIn" : "in"}
          options={[{ value: "in", label: copy.includesShort }, { value: "notIn", label: copy.excludesShort }]}
          disabled={disabled} onChange={operator => update({ ...rule, operator })} />
      ) : null}
      renderConditionEditor={({ value: rule, onChange: update }) => (
        <CustomerRuleEditor rule={rule} fields={fields} locale={locale} side={side}
          operational={operational} operationalContext={operationalContext} onChange={update} />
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
              const id = operational && fieldName === PREVIEW_CUSTOMER_FIELD_NAMES.customerPartyId
                ? "customer-criterion-" + crypto.randomUUID()
                : nextCustomerConditionId(value, "customer-criterion");
              const initialValue = operational && operationalContext && fieldName === PREVIEW_CUSTOMER_FIELD_NAMES.customerPartyId
                ? createDraftCustomerSelectionReference(operationalContext, side, directCustomerCriterionId(id, side))
                : [];
              const rule: CustomerRule = { id, field: fieldName, operator: "in", value: initialValue };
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
                ? (copy.allOptionsHaveBeenAdded)
                : (copy.chooseASelectionType)}
            </option>
            {availableFields.map((field) => (
              <option key={field.name} value={field.name}>{field.labelEn}</option>
            ))}
          </Select>
        </label>
      )}
      labels={{
        all: copy.allOfThese,
        allShort: copy.all,
        any: copy.anyOfThese,
        anyShort: copy.any,
        not: copy.invertedResult,
        notToggle: copy.invertResult,
        condition: copy.criterion,
        addGroup: copy.addSet,
        removeGroup: copy.removeSet,
        removeCondition: copy.removeCriterion,
        emptyGroupTitle: copy.noCriteriaAddedYet,
        emptyGroupHint: copy.chooseACriterionToAdd,
        connectorAll: copy.and,
        connectorAny: copy.or,
        limitReached: copy.theConditionCountOrNesting,
        itemCount: (count) => count.toLocaleString(culture) + copy.items,
        combinationLabel: copy.combinationLabel,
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
  return isOperationalCustomerSelectionReference(rule.value)
    ? parseCustomerSelectionReference(rule.value).ok
    : Array.isArray(rule.value) && rule.value.length > 0;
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
  onChange,
}: {
  campaign: PreviewCampaign;
  locale: PreviewLocale;
  messages: PreviewMessages;
  onChange: (target: PreviewCustomerTarget) => void;
}) {
  const { PREVIEW_MEMBERSHIP_LEVELS, PREVIEW_CUSTOMER_GROUPS } = useApprovedCatalog();
  const { copy, culture, direction, metadata } = useCustomerTargetPresentation(locale);
  const { operational, context: operationalContext } =
    useOperationalCustomerPickerContext(campaign.id, campaign.version);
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
      labelFa: copy.directCustomerSelection,
      labelEn: copy.directCustomerSelection,
      valueEditor: "customer-picker",
    },
    {
      name: PREVIEW_CUSTOMER_FIELD_NAMES.membershipTier,
      labelFa: copy.membershipLevel,
      labelEn: copy.membershipLevel,
      valueEditor: "multi",
      options: PREVIEW_MEMBERSHIP_LEVELS.map((entry) => ({
        value: entry.id,
        labelFa: customerFixtureLabel(entry, metadata),
        labelEn: customerFixtureLabel(entry, metadata),
      })),
    },
    {
      name: PREVIEW_CUSTOMER_FIELD_NAMES.customerSegment,
      labelFa: copy.customerGroups,
      labelEn: copy.customerGroups,
      valueEditor: "multi",
      options: PREVIEW_CUSTOMER_GROUPS.map((entry) => ({
        value: entry.id,
        labelFa: customerFixtureLabel(entry, metadata),
        labelEn: customerFixtureLabel(entry, metadata),
      })),
    },
  ], [copy, metadata, PREVIEW_MEMBERSHIP_LEVELS, PREVIEW_CUSTOMER_GROUPS]);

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
      nextIndex = (currentIndex + (direction === "rtl" ? -1 : 1) + order.length) % order.length;
    } else if (event.key === "ArrowLeft") {
      nextIndex = (currentIndex + (direction === "rtl" ? 1 : -1) + order.length) % order.length;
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
    <section className="min-w-0 space-y-3" dir={direction} lang={culture} data-testid="promotion-preview-target-customers">
      <div className="space-y-3">
        <div>
          <h3 className="text-sm font-semibold">{copy.customerTargetTitle}</h3>
          <p className="mt-1 text-xs text-muted">
            {copy.manageIncludedAndExcludedCustomers}
          </p>
        </div>

        <div
          className="grid min-w-0 grid-cols-3 gap-1 sm:gap-2"
          role="tablist"
          aria-orientation="horizontal"
          aria-label={copy.customerTargeting}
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
            {copy.allCustomers}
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
            {copy.dynamicSelection}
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
            <span className="min-w-0">{copy.excludedCustomers}</span>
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
            aria-label={copy.allCustomers}
            className="min-w-0"
          >
            <Card className="min-w-0 !p-3 sm:!p-4">
              <p className="text-sm">
                {copy.allCustomersInTheCampaign}
              </p>
            </Card>
          </div>
        ) : activePanel === "dynamic" ? (
          <div
            id="promotion-target-panel-dynamic"
            role="tabpanel"
            aria-labelledby="promotion-target-tab-dynamic"
            tabIndex={0}
            aria-label={copy.dynamicSelection}
            className="min-w-0"
          >
            <Card className="min-w-0 !p-3 sm:!p-4">
              <div className="mb-3">
                <h4 className="text-sm font-semibold">{copy.defineADynamicAudience}</h4>
                <p className="mt-1 text-xs text-muted">
                  {copy.addASelectionTypeDirect}
                </p>
              </div>
              {legacyIncludeComplex ? (
                <p className="mb-3 rounded-lg border border-warning/40 bg-warning/5 p-3 text-xs text-muted" role="note">
                  {copy.someLegacyCriteriaArePreserved}
                </p>
              ) : null}
              <CustomerConditionTreeEditor
                value={target.include}
                onChange={(include) => patch({ include })}
                fields={fields}
                locale={locale}
                testId="promotion-target-include-builder"
                side="include"
                operational={operational}
                operationalContext={operationalContext}
                addConditionLabel={copy.dynamicSelectionType}
              />
              {issue || incompleteInclude ? (
                <p role="alert" className="mt-2 text-xs text-danger">
                  {copy.chooseASelectionTypeAnd}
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
            aria-label={copy.excludedCustomers}
            className="min-w-0"
          >
            <Card className="min-w-0 !p-3 sm:!p-4">
              <div className="mb-3 flex min-w-0 flex-wrap items-center justify-between gap-2">
                <div>
                  <h4 className="text-sm font-semibold">{copy.excludedCustomers}</h4>
                  <p className="mt-1 text-xs text-muted">
                    {copy.anyoneMatchingAnExclusionIs}
                  </p>
                </div>
                <span className="rounded-full bg-warning/10 px-2.5 py-1 text-xs font-semibold tabular-nums text-warning">
                  {exclusionCount.toLocaleString(culture)} {copy.selected}
                </span>
              </div>
              {legacyExcludeComplex ? (
                <p className="mb-3 rounded-lg border border-warning/40 bg-warning/5 p-3 text-xs text-muted" role="note">
                  {copy.theLegacyExclusionStructureIs}
                </p>
              ) : null}
              <CustomerConditionTreeEditor
                value={target.exclude}
                onChange={(exclude) => patch({ exclude: { ...exclude, combinator: "or", not: false } })}
                fields={fields}
                locale={locale}
                testId="promotion-target-exclude-builder"
                side="exclude"
                operational={operational}
                operationalContext={operationalContext}
                addConditionLabel={copy.exclusionType}
                allowGroups={false}
                allowNegation={false}
                allowOperatorChange={false}
                fixedRootOperator="any"
              />
              {incompleteExclude ? (
                <p className="mt-2 text-xs text-warning">
                  {copy.anIncompleteExclusionHasBeen}
                </p>
              ) : null}
            </Card>
          </div>
        )}

        <p className="text-[11px] text-muted">
          {copy.selectedCustomersAreReviewedInside}
        </p>
      </div>
    </section>
  );
}


