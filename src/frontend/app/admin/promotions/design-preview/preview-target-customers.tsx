"use client";

import { useCallback, useMemo, useRef, useState, type ComponentType } from "react";
import type { RuleType } from "react-querybuilder";
import {
  AppConditionBuilder,
  AppGridSelectionDialog,
  AppMultiSelect,
  Button,
  formatJalaliDate,
  Card,
  Select,
  createClientGridQueryAdapter,
  type AppConditionField,
  type AppConditionValueEditorProps,
} from "../../../../design-system";
import type { GridColumnDef, GridServerQuery } from "../../../../design-system/data-grid";
import { useRegistryLocale } from "../../../../lib/i18n/locale-context";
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
  const registry = useRegistryLocale();
  const { culture, direction } = registry.locale;
  const rows = useMemo(() => selectedRows(value), [value]);
  const columns = useMemo(() => customerColumns(locale), [locale]);
  const queryAdapter = useCallback((query: GridServerQuery) => queryCustomers(query, columns), [columns]);
  const [open, setOpen] = useState(false);
  const selectedPageResolver = useCallback(async (selected: readonly CustomerTableRow[]) => selected.map(enrichCustomer), []);
  const fa = locale === "fa";

  return (
    <div className="flex min-w-0 flex-wrap items-center justify-between gap-2 rounded-lg bg-secondary/30 p-2">
      <div className="min-w-0">
        <p className="text-sm font-medium">{rows.length.toLocaleString(culture)} {fa ? "مشتری انتخاب‌شده" : "selected customers"}</p>
        {rows.length === 0 ? <p className="mt-0.5 text-xs text-muted">{fa ? "هنوز مشتری‌ای انتخاب نشده است." : "No customers selected yet."}</p> : null}
      </div>
      <Button type="button" tone="secondary" onClick={() => setOpen(true)} data-testid="promotion-customer-open-picker">
        {fa ? "مدیریت انتخاب مشتریان" : "Manage customers"}
      </Button>
      <CustomerPickerDialog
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
      />
    </div>
  );
}

function CustomerPickerDialog({
  open,
  onClose,
  onConfirm,
  title,
  description,
  columns,
  queryAdapter,
  initialSelected,
  selectedPageResolver,
  locale,
  direction,
  culture,
}: {
  open: boolean;
  onClose: () => void;
  onConfirm: (rows: readonly CustomerTableRow[]) => void;
  title: string;
  description: string;
  columns: GridColumnDef<CustomerTableRow>[];
  queryAdapter: (query: GridServerQuery) => Promise<{ rows: CustomerTableRow[]; total: number }>;
  initialSelected: CustomerTableRow[];
  selectedPageResolver: (rows: readonly CustomerTableRow[]) => Promise<CustomerTableRow[]>;
  locale: "fa" | "en";
  direction: "rtl" | "ltr";
  culture: string;
}) {
  const fa = direction === "rtl";
  return (
    <AppGridSelectionDialog<CustomerTableRow>
      open={open}
      onClose={onClose}
      onConfirm={onConfirm}
      title={title}
      description={description}
      columns={columns}
      queryAdapter={queryAdapter}
      initialSelected={initialSelected}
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

function hasCriterion(condition: PreviewCustomerCondition, field: CustomerCriterionField): boolean {
  return directRules(condition).some((rule) => rule.field === field);
}

function isComplete(rule: CustomerRule): boolean {
  return Array.isArray(rule.value) && rule.value.length > 0;
}

function CustomerCriterionRow({
  rule,
  bucket,
  index,
  locale,
  onChange,
  onRemove,
}: {
  rule: CustomerRule;
  bucket: CriterionBucket;
  index: number;
  locale: PreviewLocale;
  onChange: (value: unknown) => void;
  onRemove: () => void;
}) {
  const fa = locale === "fa";
  const membership = rule.field === PREVIEW_CUSTOMER_FIELD_NAMES.membershipTier;
  const title = membership ? (fa ? "سطح عضویت" : "Membership level") : (fa ? "انتخاب مستقیم مشتری" : "Direct customer selection");
  const values = Array.isArray(rule.value) ? rule.value.map(String) : [];
  const membershipOptions = PREVIEW_MEMBERSHIP_LEVELS.map((entry) => ({
    value: entry.id,
    label: locale === "fa" ? entry.labels["lang-fa"] : entry.labels["lang-en"],
    searchText: entry.labels["lang-fa"] + " " + entry.labels["lang-en"] + " " + entry.id,
  }));

  return (
    <article className="min-w-0 rounded-lg border border-border bg-surface p-3" data-testid={"promotion-customer-criterion-" + bucket + "-" + rule.id}>
      <header className="mb-2 flex min-w-0 items-center gap-2">
        <span className="flex size-6 shrink-0 items-center justify-center rounded-full bg-secondary text-[11px] tabular-nums">{(index + 1).toLocaleString(fa ? "fa-IR" : "en-US")}</span>
        <h4 className="min-w-0 flex-1 text-sm font-semibold">{title}</h4>
        <Button type="button" tone="ghost" className="min-h-8 px-2 text-xs text-danger" onClick={onRemove}>
          {fa ? "حذف" : "Remove"}
        </Button>
      </header>
      {membership ? (
        <AppMultiSelect
          options={membershipOptions}
          value={values}
          onChange={onChange}
          label={title}
          placeholder={fa ? "یک یا چند سطح عضویت انتخاب کنید" : "Choose one or more membership levels"}
          searchLabel={fa ? "جستجوی سطح عضویت" : "Search membership levels"}
          emptyLabel={fa ? "سطحی پیدا نشد" : "No membership levels found"}
          testId={"promotion-customer-membership-" + bucket}
        />
      ) : (
        <CustomerPicker
          value={rule.value}
          onChange={onChange}
          locale={locale}
          label={fa ? "انتخاب مشتریان" : "Select customers"}
        />
      )}
      {!isComplete(rule) ? (
        <p className="mt-2 text-[11px] text-warning">{fa ? "برای تکمیل این معیار، حداقل یک مورد انتخاب کنید." : "Choose at least one value to complete this criterion."}</p>
      ) : null}
    </article>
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
  const legacyComplex = hasNestedGroups(target.include) || hasNestedGroups(target.exclude);

  const fields = useMemo((): AppConditionField[] => [
    {
      name: PREVIEW_CUSTOMER_FIELD_NAMES.membershipTier,
      labelFa: messages.customerFieldMembership,
      labelEn: messages.customerFieldMembership,
      valueEditor: "multi",
      options: PREVIEW_MEMBERSHIP_LEVELS.map((entry) => ({
        value: entry.id,
        labelFa: entry.labels["lang-fa"],
        labelEn: entry.labels["lang-en"],
      })),
    },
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
    {
      name: PREVIEW_CUSTOMER_FIELD_NAMES.customerPartyId,
      labelFa: messages.customerFieldDirect,
      labelEn: messages.customerFieldDirect,
      valueEditor: "customer-picker",
    },
  ], [messages]);

  const DirectEditor = (props: AppConditionValueEditorProps) => (
    <CustomerPicker
      value={props.value}
      onChange={props.onChange}
      locale={locale}
      label={props.field.labelFa}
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

  const updateCriterion = (bucket: CriterionBucket, id: string, value: unknown) => {
    const current = bucket === "include" ? target.include : target.exclude;
    const next: PreviewCustomerCondition = {
      ...current,
      rules: current.rules.map((node) => {
        if (isGroup(node) || node.id !== id) return node;
        return { ...node, value };
      }),
    };
    if (bucket === "include") patch({ include: next });
    else patch({ exclude: next });
  };

  const removeCriterion = (bucket: CriterionBucket, id: string) => {
    const current = bucket === "include" ? target.include : target.exclude;
    const next: PreviewCustomerCondition = {
      ...current,
      rules: current.rules.filter((node) => isGroup(node) || node.id !== id),
    };
    if (bucket === "include") patch({ include: next });
    else patch({ exclude: next });
  };

  const membershipActive = target.mode === "selected" && hasCriterion(target.include, PREVIEW_CUSTOMER_FIELD_NAMES.membershipTier);
  const directActive = target.mode === "selected" && hasCriterion(target.include, PREVIEW_CUSTOMER_FIELD_NAMES.customerPartyId);
  const incompleteInclude = includeRules.some((rule) => !isComplete(rule));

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
          <div className="flex min-w-0 flex-wrap items-center justify-between gap-2">
            <div>
              <h4 className="text-sm font-semibold">{fa ? "مشتریان مشمول" : "Included customers"}</h4>
              <p className="mt-0.5 text-xs text-muted">{fa ? "معیارهای زیر مشخص می‌کنند چه کسانی وارد کمپین شوند." : "These criteria define who enters the campaign."}</p>
            </div>
            <div className="inline-flex flex-wrap gap-1 rounded-lg border border-border bg-secondary/30 p-1" role="group" aria-label={fa ? "ارتباط معیارهای شمول" : "How inclusion criteria combine"}>
              <Button type="button" tone={target.include.combinator === "and" ? "primary" : "ghost"} className="min-h-8 px-3 text-xs" aria-pressed={target.include.combinator === "and"} onClick={() => patch({ include: { ...target.include, combinator: "and", not: false } })}>
                {fa ? "همه معیارها" : "All criteria"}
              </Button>
              <Button type="button" tone={target.include.combinator === "or" ? "primary" : "ghost"} className="min-h-8 px-3 text-xs" aria-pressed={target.include.combinator === "or"} onClick={() => patch({ include: { ...target.include, combinator: "or", not: false } })}>
                {fa ? "حداقل یکی" : "Any criterion"}
              </Button>
            </div>
          </div>

          {includeRules.length === 0 ? (
            <p className="mt-3 rounded-lg border border-dashed border-border px-3 py-4 text-center text-sm text-muted">
              {fa ? "یک معیار انتخاب کنید تا مخاطبان کمپین مشخص شوند." : "Add a criterion to define the campaign audience."}
            </p>
          ) : (
            <div className="mt-3 space-y-2">
              {includeRules.map((rule, index) => (
                <CustomerCriterionRow
                  key={rule.id}
                  rule={rule}
                  bucket="include"
                  index={index}
                  locale={locale}
                  onChange={(value) => updateCriterion("include", String(rule.id), value)}
                  onRemove={() => removeCriterion("include", String(rule.id))}
                />
              ))}
            </div>
          )}

          <label className="mt-3 grid min-w-0 gap-1 text-sm">
            <span>{fa ? "افزودن معیار دیگر" : "Add another criterion"}</span>
            <Select
              value=""
              onChange={(event) => {
                const field = event.target.value as CustomerCriterionField | "";
                if (field) addCriterion("include", field);
              }}
              data-testid="promotion-customer-add-include"
            >
              <option value="">{fa ? "نوع معیار را انتخاب کنید…" : "Choose a criterion…"}</option>
              {!hasCriterion(target.include, PREVIEW_CUSTOMER_FIELD_NAMES.membershipTier) ? <option value={PREVIEW_CUSTOMER_FIELD_NAMES.membershipTier}>{fa ? "سطح عضویت" : "Membership level"}</option> : null}
              {!hasCriterion(target.include, PREVIEW_CUSTOMER_FIELD_NAMES.customerPartyId) ? <option value={PREVIEW_CUSTOMER_FIELD_NAMES.customerPartyId}>{fa ? "انتخاب مستقیم مشتری" : "Direct customer selection"}</option> : null}
            </Select>
          </label>
          {issue || incompleteInclude ? (
            <p role="alert" className="mt-2 text-xs text-danger">
              {fa ? "برای فعال شدن این حالت، حداقل یک معیار کامل و دارای انتخاب لازم است." : "Complete at least one inclusion criterion before this audience can qualify."}
            </p>
          ) : null}
        </Card>
      ) : (
        <Card className="!p-3">
          <p className="text-sm">{fa ? "تمام مشتریان مشمول کمپین هستند؛ فقط مشتریان بخش استثنا از دریافت تخفیف خارج می‌شوند." : "All customers are included; only customers listed under exclusions are left out."}</p>
        </Card>
      )}

      <Card className="min-w-0 !p-3 sm:!p-4">
        <div className="flex min-w-0 flex-wrap items-center justify-between gap-2">
          <div>
            <h4 className="text-sm font-semibold">{fa ? "مشتریان مستثنا" : "Excluded customers"}</h4>
            <p className="mt-0.5 text-xs text-muted">
              {fa ? "هر مشتری که با یکی از موارد زیر تطبیق داشته باشد، حتی در صورت شمول، تخفیف نمی‌گیرد." : "Anyone matching an exclusion is left out, even if they match the inclusion criteria."}
            </p>
          </div>
          <span className="rounded-full bg-secondary px-2 py-1 text-xs tabular-nums">{excludeRules.length.toLocaleString(fa ? "fa-IR" : "en-US")}</span>
        </div>
        {excludeRules.length > 0 ? (
          <div className="mt-3 space-y-2">
            {excludeRules.map((rule, index) => (
              <CustomerCriterionRow
                key={rule.id}
                rule={rule}
                bucket="exclude"
                index={index}
                locale={locale}
                onChange={(value) => updateCriterion("exclude", String(rule.id), value)}
                onRemove={() => removeCriterion("exclude", String(rule.id))}
              />
            ))}
          </div>
        ) : (
          <p className="mt-3 text-xs text-muted">{fa ? "هنوز استثنایی تعریف نشده است." : "No exclusions have been added."}</p>
        )}
        <label className="mt-3 grid min-w-0 gap-1 text-sm">
          <span>{fa ? "افزودن استثنا" : "Add an exclusion"}</span>
          <Select
            value=""
            onChange={(event) => {
              const field = event.target.value as CustomerCriterionField | "";
              if (field) addCriterion("exclude", field);
            }}
            data-testid="promotion-customer-add-exclude"
          >
            <option value="">{fa ? "نوع استثنا را انتخاب کنید…" : "Choose an exclusion…"}</option>
            {!hasCriterion(target.exclude, PREVIEW_CUSTOMER_FIELD_NAMES.membershipTier) ? <option value={PREVIEW_CUSTOMER_FIELD_NAMES.membershipTier}>{fa ? "سطح عضویت" : "Membership level"}</option> : null}
            {!hasCriterion(target.exclude, PREVIEW_CUSTOMER_FIELD_NAMES.customerPartyId) ? <option value={PREVIEW_CUSTOMER_FIELD_NAMES.customerPartyId}>{fa ? "انتخاب مستقیم مشتری" : "Direct customer selection"}</option> : null}
          </Select>
        </label>
      </Card>

      {legacyComplex ? (
        <details className="rounded-lg border border-border bg-secondary/20 p-3">
          <summary className="cursor-pointer text-xs font-semibold">{fa ? "ویرایش ساختار ترکیبی قبلی" : "Edit legacy combined criteria"}</summary>
          <div className="mt-3 space-y-3">
            <AppConditionBuilder
              value={target.include}
              onChange={(include) => patch({ include })}
              fields={fields}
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
              valueEditors={valueEditors}
            />
            <AppConditionBuilder
              value={target.exclude}
              onChange={(exclude) => patch({ exclude })}
              fields={fields}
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
              valueEditors={valueEditors}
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
