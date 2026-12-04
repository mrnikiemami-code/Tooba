import type { RuleGroupType, RuleType } from "react-querybuilder";

/** Legacy query shape retained for customer-target persistence and evaluation. */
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

export type AppConditionTreeOperator = "all" | "any" | "not";

export type AppConditionTreeCondition<TValue> = {
  kind: "condition";
  id: string;
  value: TValue;
};

export type AppConditionTreeGroup<TValue> = {
  kind: "group";
  id: string;
  operator: AppConditionTreeOperator;
  children: AppConditionTreeNode<TValue>[];
};

export type AppConditionTreeNode<TValue> =
  | AppConditionTreeGroup<TValue>
  | AppConditionTreeCondition<TValue>;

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
