"use client";

import QueryBuilder, { RuleGroup as RqbRuleGroup } from "react-querybuilder";
import type { ActionProps, RuleGroupProps, RuleGroupType, ValueEditorProps } from "react-querybuilder";
import { Trash2 } from "lucide-react";
import { Button, Input } from "../primitives/core";
import { AppMultiSelect } from "../app-multi-select/AppMultiSelect.tsx";
import { cn } from "../cn";
import {
  type AppConditionField,
  type AppConditionGroup,
  type AppConditionValueEditorProps,
} from "./condition-types.ts";

export type AppConditionBuilderProps = {
  value: AppConditionGroup;
  onChange: (value: AppConditionGroup) => void;
  fields: readonly AppConditionField[];
  locale: "fa" | "en";
  testId: string;
  addRuleLabel: string;
  addGroupLabel: string;
  removeLabel: string;
  notLabel: string;
  emptyLabel: string;
  allLabel: string;
  anyLabel: string;
  operatorInLabel: string;
  operatorNotInLabel: string;
  valueEditors?: Partial<Record<AppConditionField["valueEditor"], React.ComponentType<AppConditionValueEditorProps>>>;
  disabled?: boolean;
  /** Flat authoring mode: external quick-add, no nested groups or per-group NOT controls. */
  simpleMode?: boolean;
  /** Hide the root combinator when the caller owns a fixed all/any policy (for example exclusions). */
  hideCombinator?: boolean;
};

function fieldLabel(field: AppConditionField, locale: "fa" | "en"): string {
  return locale === "fa" ? field.labelFa : field.labelEn;
}

function StyledRuleGroup(props: RuleGroupProps) {
  const depth = props.path?.length ?? 0;
  const tint = depth === 0
    ? "border-border bg-surface"
    : depth % 2 === 1
      ? "border-primary/35 border-s-4 border-s-primary bg-primary/5"
      : "border-success/35 border-s-4 border-s-success bg-success/5";
  return (
    <div className={cn("min-w-0 rounded-xl border p-2 sm:p-3", tint)} data-condition-depth={depth}>
      <RqbRuleGroup {...props} />
    </div>
  );
}

export function AppConditionBuilder({
  value,
  onChange,
  fields,
  locale,
  testId,
  addRuleLabel,
  addGroupLabel,
  removeLabel,
  notLabel,
  emptyLabel,
  allLabel,
  anyLabel,
  operatorInLabel,
  operatorNotInLabel,
  valueEditors,
  disabled = false,
  simpleMode = false,
  hideCombinator = false,
}: AppConditionBuilderProps) {
  const fieldMap = new Map(fields.map((field) => [field.name, field]));
  const query = value as unknown as RuleGroupType;
  const rqbFields = fields.map((field) => ({ name: field.name, label: fieldLabel(field, locale), valueEditorType: "text" as const }));

  const Action = ({ label, handleOnClick }: ActionProps) => {
    if (simpleMode && (label === addRuleLabel || label === addGroupLabel)) return null;
    const remove = label === removeLabel;
    return (
      <Button type="button" tone="ghost" aria-label={remove ? removeLabel : undefined} className={cn("min-h-8 px-2 text-xs", remove && "text-danger")} onClick={(event) => handleOnClick(event)} disabled={disabled}>
        {remove ? <Trash2 size={14} aria-hidden /> : label}
      </Button>
    );
  };

  const ValueEditor = (props: ValueEditorProps) => {
    const definition = fieldMap.get(String(props.field));
    if (!definition) return <Input value={String(props.value ?? "")} onChange={(event) => props.handleOnChange(event.target.value)} disabled={disabled} />;
    const custom = valueEditors?.[definition.valueEditor];
    if (custom) {
      const Custom = custom;
      return <Custom field={definition} value={props.value} onChange={props.handleOnChange} locale={locale} />;
    }
    if (definition.valueEditor === "multi") return (
      <AppMultiSelect
        options={(definition.options ?? []).map((option) => ({ value: option.value, label: locale === "fa" ? option.labelFa : option.labelEn, searchText: option.labelFa + " " + option.labelEn + " " + option.value }))}
        value={Array.isArray(props.value) ? props.value.map(String) : []}
        onChange={props.handleOnChange}
        label={fieldLabel(definition, locale)}
        placeholder={locale === "fa" ? "انتخاب مقادیر" : "Select values"}
        searchLabel={locale === "fa" ? "جستجوی مقدار" : "Search values"}
        emptyLabel={locale === "fa" ? "موردی یافت نشد" : "No results"}
        disabled={disabled}
        testId={testId + "-" + definition.name}
      />
    );
    if (definition.valueEditor === "number") return <Input type="number" value={String(props.value ?? "")} onChange={(event) => props.handleOnChange(event.target.value === "" ? null : Number(event.target.value))} disabled={disabled} />;
    return <Input value={String(props.value ?? "")} onChange={(event) => props.handleOnChange(event.target.value)} disabled={disabled} />;
  };

  return (
    <div className={cn("min-w-0", disabled && "pointer-events-none opacity-70")} data-testid={testId} dir={locale === "fa" ? "rtl" : "ltr"} aria-disabled={disabled}>
      <QueryBuilder
        query={query}
        onQueryChange={(next) => onChange(next as unknown as AppConditionGroup)}
        fields={rqbFields}
        operators={simpleMode ? [{ name: "in", label: operatorInLabel }] : [{ name: "in", label: operatorInLabel }, { name: "notIn", label: operatorNotInLabel }]}
        combinators={[{ name: "and", label: allLabel }, { name: "or", label: anyLabel }]}
        controlElements={{
          actionElement: Action,
          addRuleAction: Action,
          addGroupAction: Action,
          removeRuleAction: Action,
          removeGroupAction: Action,
          valueEditor: ValueEditor,
          ruleGroup: StyledRuleGroup,
        }}
        translations={{
          addRule: { label: addRuleLabel, title: addRuleLabel },
          addGroup: { label: addGroupLabel, title: addGroupLabel },
          removeRule: { label: removeLabel, title: removeLabel },
          removeGroup: { label: removeLabel, title: removeLabel },
          notToggle: { label: notLabel, title: notLabel },
          combinators: { title: locale === "fa" ? "ترکیب" : "Combine" },
          fields: { title: locale === "fa" ? "فیلد" : "Field" },
          operators: { title: locale === "fa" ? "عملگر" : "Operator" },
          value: { title: locale === "fa" ? "مقدار" : "Value" },
        }}
        showCloneButtons={false}
        showLockButtons={false}
        showShiftActions={false}
        showNotToggle={!simpleMode}
        controlClassnames={{
          queryBuilder: "min-w-0 space-y-2",
          ruleGroup: "min-w-0 rounded-ds p-1 sm:p-2",
          header: simpleMode && hideCombinator ? "hidden" : "flex min-w-0 flex-wrap items-center gap-1.5",
          body: "mt-3 min-w-0 space-y-2",
          rule: "grid min-w-0 gap-2 rounded-xl border border-border/70 bg-surface p-3 sm:grid-cols-[minmax(0,1fr)_minmax(0,0.8fr)_minmax(0,1.6fr)_auto] sm:items-start",
          fields: "min-h-9 w-full min-w-0 rounded-ds border border-border bg-surface px-2 text-xs",
          operators: "min-h-9 w-full min-w-0 rounded-ds border border-border bg-surface px-2 text-xs",
          value: "min-w-0",
          combinators: simpleMode && hideCombinator ? "hidden" : "min-h-9 rounded-full border border-info/30 bg-info/10 px-3 text-xs font-semibold text-info",
          notToggle: "inline-flex items-center gap-1 text-xs",
          addRule: simpleMode ? "hidden" : "min-h-8",
          addGroup: simpleMode ? "hidden" : "min-h-8",
          removeRule: "min-h-8",
          removeGroup: "min-h-8",
        }}
        getDefaultField={fields[0]?.name}
      />
      {value.rules.length === 0 ? <p className="text-[11px] text-muted">{emptyLabel}</p> : null}
    </div>
  );
}

