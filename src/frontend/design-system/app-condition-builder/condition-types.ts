import type { RuleGroupType, RuleType } from "react-querybuilder";

/** App-owned structural aliases; React Query Builder is the implementation, not the domain contract. */
export type AppConditionRule = RuleType<string, string, unknown>;
export type AppConditionGroup = RuleGroupType<AppConditionRule>;

export type AppConditionValueEditor = "multi" | "text" | "number" | "customer-picker";

export type AppConditionOption = {
  value: string;
  labelFa: string;
  labelEn: string;
};

export type AppConditionField = {
  name: string;
  labelFa: string;
  labelEn: string;
  valueEditor: AppConditionValueEditor;
  options?: readonly AppConditionOption[];
};

export type AppConditionValueEditorProps = {
  field: AppConditionField;
  value: unknown;
  onChange: (value: unknown) => void;
  locale: "fa" | "en";
};

export function appEmptyCondition(id: string): AppConditionGroup {
  return { id, combinator: "and", not: false, rules: [] };
}

export function appConditionRuleCount(group: AppConditionGroup): number {
  return group.rules.reduce((count, node) => {
    if ("rules" in node) return count + appConditionRuleCount(node as AppConditionGroup);
    return count + 1;
  }, 0);
}

export function appConditionIsEmpty(group: AppConditionGroup): boolean {
  return group.rules.length === 0;
}
