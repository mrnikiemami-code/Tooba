/**
 * TOOBA-PROMOTION-P0 — هدف‌گیری مشتری در سطح کمپین (منبع واحد).
 * درخت مشتریان از AppConditionBuilder می‌آید؛ استثناها همیشه مقدم‌اند.
 */
import type { RuleGroupType, RuleType } from "react-querybuilder";
import {
  cloneCustomerSelectionReference,
  customerSelectionEffectiveCount,
  isOperationalCustomerSelectionReference,
  parseCustomerSelectionReference,
} from "./preview-customer-selection-reference.ts";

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

function previewCloneRuleValue(value: unknown): unknown {
  if (Array.isArray(value)) {
    return value.map((item) => isOperationalCustomerSelectionReference(item)
      ? cloneCustomerSelectionReference(item)
      : item && typeof item === "object" ? { ...item } : item);
  }
  return isOperationalCustomerSelectionReference(value) ? cloneCustomerSelectionReference(value) : value;
}

export function previewCloneCustomerCondition(condition: PreviewCustomerCondition): PreviewCustomerCondition {
  return {
    ...condition,
    rules: condition.rules.map((rule) =>
      "rules" in rule
        ? previewCloneCustomerCondition(rule as PreviewCustomerCondition)
        : { ...(rule as RuleType<string, string, unknown>), value: previewCloneRuleValue((rule as RuleType<string, string, unknown>).value) },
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
  if (!Array.isArray(value)) {
    if (isOperationalCustomerSelectionReference(value)) return [];
    if (value && typeof value === "object" && (value as { kind?: unknown }).kind === "serverSelectionPreview") return [];
    return value == null ? [] : [String(value)];
  }
  return value.flatMap((item) => {
    if (typeof item === "string") return item.trim() ? [item] : [];
    if (isOperationalCustomerSelectionReference(item)) return [];
    if (item && typeof item === "object" && "id" in item) {
      const id = (item as { id: unknown }).id;
      return typeof id === "string" && id.trim() ? [id] : [];
    }
    return [];
  });
}

/** Count actual selected values; an authored but incomplete rule contributes zero. */
export function previewCustomerConditionSelectedCount(condition: PreviewCustomerCondition): number {
  return condition.rules.reduce((total, node) => {
    if ("rules" in node) {
      return total + previewCustomerConditionSelectedCount(node as PreviewCustomerCondition);
    }
    const value = (node as RuleType<string, string, unknown>).value;
    if (isOperationalCustomerSelectionReference(value)) {
      const parsed = parseCustomerSelectionReference(value);
      return total + (parsed.ok ? customerSelectionEffectiveCount(parsed.reference) : 0);
    }
    if (!Array.isArray(value)) {
      return total + (value == null || value === "" ? 0 : 1);
    }
    const selectedCount = value.reduce((count, item) => {
      if (typeof item === "string") return count + (item.trim() ? 1 : 0);
      if (!item || typeof item !== "object") return count;
      if (isOperationalCustomerSelectionReference(item)) {
        const parsed = parseCustomerSelectionReference(item);
        return count + (parsed.ok ? customerSelectionEffectiveCount(parsed.reference) : 0);
      }
      const preview = item as { kind?: unknown; selectedCount?: unknown; id?: unknown };
      if (preview.kind === "serverSelectionPreview") {
        const amount = Number(preview.selectedCount);
        return count + (Number.isFinite(amount) && amount > 0 ? amount : 0);
      }
      return typeof preview.id === "string" && preview.id.trim() ? count + 1 : count;
    }, 0);
    return total + selectedCount;
  }, 0);
}

/** True when any exclusion criterion has been authored, even if its value is incomplete. */
export function previewCustomerConditionHasCriteria(condition: PreviewCustomerCondition): boolean {
  return condition.rules.length > 0;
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
