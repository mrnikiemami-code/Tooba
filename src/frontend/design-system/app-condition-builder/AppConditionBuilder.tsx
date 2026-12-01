"use client";

import QueryBuilder from "react-querybuilder";
import type { ActionProps, RuleGroupType, ValueEditorProps } from "react-querybuilder";
import { Button, Checkbox, Input } from "../primitives/core";
import { cn } from "../cn";
import {
  type AppConditionField,
  type AppConditionGroup,
  type AppConditionOption,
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
};

function fieldLabel(field: AppConditionField, locale: "fa" | "en"): string {
  return locale === "fa" ? field.labelFa : field.labelEn;
}

function optionLabel(option: AppConditionOption, locale: "fa" | "en"): string {
  return locale === "fa" ? option.labelFa : option.labelEn;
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
}: AppConditionBuilderProps) {
  const fieldMap = new Map(fields.map((field) => [field.name, field]));
  const query = value as unknown as RuleGroupType;
  const rqbFields = fields.map((field) => ({
    name: field.name,
    label: fieldLabel(field, locale),
    valueEditorType: "text" as const,
  }));

  const Action = ({ label, handleOnClick }: ActionProps) => (
    <Button type="button" tone="ghost" className="min-h-8 px-2 text-xs" onClick={(event) => handleOnClick(event)} disabled={disabled}>
      {label}
    </Button>
  );

  const ValueEditor = (props: ValueEditorProps) => {
    const definition = fieldMap.get(String(props.field));
    if (!definition) return <Input value={String(props.value ?? "")} onChange={(event) => props.handleOnChange(event.target.value)} disabled={disabled} />;
    const custom = valueEditors?.[definition.valueEditor];
    if (custom) {
      const Custom = custom;
      return <Custom field={definition} value={props.value} onChange={props.handleOnChange} locale={locale} />;
    }
    if (definition.valueEditor === "multi") {
      const current = Array.isArray(props.value) ? props.value.map(String) : [];
      return (
        <div className="flex min-w-0 flex-wrap gap-x-3 gap-y-1" role="group" aria-label={fieldLabel(definition, locale)}>
          {(definition.options ?? []).map((option) => (
            <Checkbox
              key={option.value}
              label={optionLabel(option, locale)}
              checked={current.includes(option.value)}
              disabled={disabled}
              onChange={(event) => props.handleOnChange(event.target.checked ? [...current, option.value] : current.filter((item) => item !== option.value))}
            />
          ))}
        </div>
      );
    }
    if (definition.valueEditor === "number") {
      return <Input type="number" value={String(props.value ?? "")} onChange={(event) => props.handleOnChange(event.target.value === "" ? null : Number(event.target.value))} disabled={disabled} />;
    }
    return <Input value={String(props.value ?? "")} onChange={(event) => props.handleOnChange(event.target.value)} disabled={disabled} />;
  };

  return (
    <div
      className={cn("min-w-0", disabled && "pointer-events-none opacity-70")}
      data-testid={testId}
      dir={locale === "fa" ? "rtl" : "ltr"}
      aria-disabled={disabled}
    >
      <QueryBuilder
        query={query}
        onQueryChange={(next) => onChange(next as unknown as AppConditionGroup)}
        fields={rqbFields}
        operators={[
          { name: "in", label: operatorInLabel },
          { name: "notIn", label: operatorNotInLabel },
        ]}
        combinators={[
          { name: "and", label: allLabel },
          { name: "or", label: anyLabel },
        ]}
        controlElements={{
          actionElement: Action,
          addRuleAction: Action,
          addGroupAction: Action,
          removeRuleAction: Action,
          removeGroupAction: Action,
          valueEditor: ValueEditor,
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
        showNotToggle
        controlClassnames={{
          queryBuilder: "min-w-0 space-y-2",
          ruleGroup: "min-w-0 rounded-ds border border-border bg-surface p-2 sm:p-3",
          header: "flex min-w-0 flex-wrap items-center gap-1.5",
          body: "mt-2 min-w-0 space-y-2",
          rule: "grid min-w-0 gap-2 rounded-ds border border-border/70 bg-secondary/20 p-2 sm:grid-cols-[minmax(0,1fr)_minmax(0,0.8fr)_minmax(0,1.6fr)_auto] sm:items-start",
          fields: "min-h-9 w-full min-w-0 rounded-ds border border-border bg-surface px-2 text-xs",
          operators: "min-h-9 w-full min-w-0 rounded-ds border border-border bg-surface px-2 text-xs",
          value: "min-w-0",
          combinators: "min-h-8 rounded-ds border border-border bg-surface px-2 text-xs",
          notToggle: "inline-flex items-center gap-1 text-xs",
          addRule: "min-h-8",
          addGroup: "min-h-8",
          removeRule: "min-h-8",
          removeGroup: "min-h-8",
        }}
        getDefaultField={fields[0]?.name}
      />
      {value.rules.length === 0 ? <p className="text-[11px] text-muted">{emptyLabel}</p> : null}
    </div>
  );
}
