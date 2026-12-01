/**
 * TOOBA-PROMOTION-P0 — هدف‌گیری مشتری در سطح کمپین (منبع واحد).
 * درخت مشتریان از AppConditionBuilder می‌آید؛ استثناها همیشه مقدم‌اند.
 */
import type { RuleGroupType, RuleType } from "react-querybuilder";

export type PreviewCustomerCondition = RuleGroupType<RuleType<string, string, unknown>>;

export type PreviewCustomerTarget = {
  mode: "all" | "selected";
  include: PreviewCustomerCondition;
  exclude: PreviewCustomerCondition;
};

export type PreviewCustomerFacts = {
  customerPartyId: string;
  membershipTier?: string;
  customerGroups?: readonly string[];
};

export const PREVIEW_CUSTOMER_FIELD_NAMES = {
  membershipTier: "membershipTier",
  customerSegment: "customerSegment",
  customerPartyId: "customerPartyId",
} as const;

export function previewEmptyCustomerCondition(id: string): PreviewCustomerCondition {
  return { id, combinator: "and", not: false, rules: [] };
}

export function previewEmptyCustomerTarget(): PreviewCustomerTarget {
  return {
    mode: "all",
    include: previewEmptyCustomerCondition("customer-include"),
    exclude: previewEmptyCustomerCondition("customer-exclude"),
  };
}

export function previewCloneCustomerCondition(condition: PreviewCustomerCondition): PreviewCustomerCondition {
  return {
    ...condition,
    rules: condition.rules.map((rule) =>
      "rules" in rule
        ? previewCloneCustomerCondition(rule as PreviewCustomerCondition)
        : { ...(rule as RuleType<string, string, unknown>), value: Array.isArray((rule as RuleType<string, string, unknown>).value) ? [...(rule as RuleType<string, string, unknown>).value as unknown[]] : (rule as RuleType<string, string, unknown>).value },
    ),
  };
}

export function previewCloneCustomerTarget(target: PreviewCustomerTarget): PreviewCustomerTarget {
  return {
    mode: target.mode,
    include: previewCloneCustomerCondition(target.include),
    exclude: previewCloneCustomerCondition(target.exclude),
  };
}

function previewCustomerValueIds(value: unknown): string[] {
  if (!Array.isArray(value)) return value == null ? [] : [String(value)];
  return value.flatMap((item) => {
    if (item && typeof item === "object" && "id" in item) return [String((item as { id: unknown }).id)];
    return item == null ? [] : [String(item)];
  });
}

function previewCustomerRuleMatches(rule: RuleType<string, string, unknown>, facts: PreviewCustomerFacts): boolean {
  const values = previewCustomerValueIds(rule.value);
  const field = rule.field;
  let matched = false;
  if (field === PREVIEW_CUSTOMER_FIELD_NAMES.customerPartyId) matched = values.includes(facts.customerPartyId);
  else if (field === PREVIEW_CUSTOMER_FIELD_NAMES.membershipTier) matched = Boolean(facts.membershipTier && values.includes(facts.membershipTier));
  else if (field === PREVIEW_CUSTOMER_FIELD_NAMES.customerSegment) matched = (facts.customerGroups ?? []).some((group) => values.includes(group));
  if (rule.operator === "notIn") return !matched;
  return matched;
}

function previewCustomerConditionMatches(condition: PreviewCustomerCondition, facts: PreviewCustomerFacts): boolean {
  if (condition.rules.length === 0) return false;
  const results = condition.rules.map((rule) =>
    "rules" in rule
      ? previewCustomerConditionMatches(rule as PreviewCustomerCondition, facts)
      : previewCustomerRuleMatches(rule as RuleType<string, string, unknown>, facts),
  );
  const base = condition.combinator === "or" ? results.some(Boolean) : results.every(Boolean);
  return condition.not ? !base : base;
}

export function previewCustomerTargetMatches(target: PreviewCustomerTarget, facts: PreviewCustomerFacts): boolean {
  if (previewCustomerConditionMatches(target.exclude, facts)) return false;
  if (target.mode === "all") return true;
  return previewCustomerConditionMatches(target.include, facts);
}

export function previewCustomerTargetIssue(target: PreviewCustomerTarget): string | null {
  if (target.mode === "selected" && target.include.rules.length === 0) return "customer-target-requires-selection";
  return null;
}

export type PreviewSelectedCustomer = {
  id: string;
  actorUserId: string;
  displayName: string;
  contact: string;
  orderCount: number;
  lastActivityAt: string | null;
  status: string;
};

/** Directly selected customers are derived from the campaign-level include tree. */
export function previewSelectedCustomers(target: PreviewCustomerTarget): PreviewSelectedCustomer[] {
  const found = new Map<string, PreviewSelectedCustomer>();
  const walk = (condition: PreviewCustomerCondition) => {
    for (const rule of condition.rules) {
      if ("rules" in rule) {
        walk(rule as PreviewCustomerCondition);
        continue;
      }
      const item = rule as RuleType<string, string, unknown>;
      if (item.field !== PREVIEW_CUSTOMER_FIELD_NAMES.customerPartyId || !Array.isArray(item.value)) continue;
      for (const raw of item.value) {
        if (!raw || typeof raw !== "object") continue;
        const row = raw as Partial<PreviewSelectedCustomer>;
        if (!row.id) continue;
        found.set(row.id, {
          id: row.id,
          actorUserId: row.actorUserId ?? row.id,
          displayName: row.displayName ?? row.id,
          contact: row.contact ?? "—",
          orderCount: row.orderCount ?? 0,
          lastActivityAt: row.lastActivityAt ?? null,
          status: row.status ?? "Active",
        });
      }
    }
  };
  walk(target.include);
  return [...found.values()];
}
