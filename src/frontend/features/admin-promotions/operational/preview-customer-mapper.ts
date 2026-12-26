/**
 * Maps the approved customer-targeting design onto the server-owned customer tree contract and back.
 * Typed leaves carry real owner-issued audience reference GUIDs; direct-customer identities live only
 * in server selection sets, never in the tree definition.
 */
import type { CampaignCustomerCommitted } from "../api/campaign-customer-selection-api.ts";
import type { CampaignCustomerSelectionCommit } from "../api/campaign-customer-selection-adapter.ts";
import type {
  CampaignCustomerSide,
  CampaignCustomerTreeNode,
  CampaignCustomerTreeDefinition,
} from "../api/campaign-customer-tree-api.ts";
import type { PreviewCustomerTarget } from "../approved/preview-model-customers.ts";
import type { AppGridSelectionFilterSnapshot } from "../../../design-system/app-grid-selection/server-selection.ts";
import {
  isOperationalCustomerSelectionReference,
  normalizeCustomerSelectionFilterSnapshot,
  parseCustomerSelectionReference,
  type OperationalCustomerSelectionReference,
} from "../approved/preview-customer-selection-reference.ts";
import { deterministicGuid, isGuid } from "./preview-ids.ts";

export type CustomerMappingIssue = { code: string; ruleId?: string };

export type PreviewCustomerRule = { id: string; field: string; operator: string; value: unknown };
export type PreviewCustomerGroup = {
  id: string; combinator: string; not: boolean;
  rules: readonly (PreviewCustomerRule | PreviewCustomerGroup)[];
};

export const CUSTOMER_TREE_FIELD_NAMES = {
  membershipTier: "membershipTier",
  customerSegment: "customerSegment",
  customerPartyId: "customerPartyId",
} as const;

export type DirectCustomerCriterion = {
  criterionId: string;
  operator: "in" | "not_in";
  side: CampaignCustomerSide;
  customerIds: readonly string[];
  /** Committed server reference and staged edits hydrated from the campaign tree snapshot. */
  reference?: OperationalCustomerSelectionReference;
  /** Frozen predicate for an all-matching selection, resolved authoritatively by the server at save. */
  selectAll?: AppGridSelectionFilterSnapshot;
  selectAllCount?: number;
};

export type CustomerMappingSuccess = {
  ok: true;
  definition: CampaignCustomerTreeDefinition;
  directCriteria: readonly DirectCustomerCriterion[];
};

export type CustomerMappingResult = CustomerMappingSuccess | { ok: false; issues: CustomerMappingIssue[] };

const isGroup = (rule: PreviewCustomerRule | PreviewCustomerGroup): rule is PreviewCustomerGroup =>
  Array.isArray((rule as PreviewCustomerGroup).rules);

// A server-issued GUID is already the persisted identity. Only new preview-local IDs need mapping.
const groupId = (rule: PreviewCustomerGroup): string => isGuid(rule.id) ? rule.id.toLowerCase() : deterministicGuid("customer-group", rule.id);
const rootId = (side: CampaignCustomerSide, id: string): string => isGuid(id) ? id.toLowerCase() : deterministicGuid("customer-root", side);
const directCriterionId = (ruleId: string, side: CampaignCustomerSide): string =>
  isGuid(ruleId) ? ruleId.toLowerCase() : deterministicGuid(side === "exclude" ? "customer-direct-exclude" : "customer-direct", ruleId);
export const directCustomerCriterionId = directCriterionId;

type ExtractedRuleValues =
  | { ok: true; ids: string[]; selectAll?: AppGridSelectionFilterSnapshot; selectAllCount?: number; reference?: OperationalCustomerSelectionReference }
  | { ok: false; issue: string };

function filterSnapshotOf(raw: unknown): AppGridSelectionFilterSnapshot | null {
  return normalizeCustomerSelectionFilterSnapshot(raw);
}

/** Mirrors previewCustomerValueIds; the all-matching marker becomes a frozen server-side predicate. */
function customerRuleValues(value: unknown): ExtractedRuleValues {
  const raw: string[] = [];
  let selectAll: AppGridSelectionFilterSnapshot | undefined;
  let selectAllCount: number | undefined;
  const marker = (entry: Record<string, unknown>): { ok: true } | { ok: false; issue: string } => {
    if (selectAll) return { ok: false, issue: "customer.invalid-value" };
    const snapshot = filterSnapshotOf(entry.filterSnapshot);
    if (!snapshot) return { ok: false, issue: "customer.select-all-invalid" };
    if (entry.selectedCount !== undefined) {
      if (typeof entry.selectedCount !== "number" || !Number.isSafeInteger(entry.selectedCount) || entry.selectedCount < 0 || entry.selectedCount > 500_000) return { ok: false, issue: "customer.select-all-invalid" };
      selectAllCount = entry.selectedCount;
    }
    selectAll = snapshot;
    return { ok: true };
  };
  if (Array.isArray(value)) {
    for (const entry of value) {
      if (typeof entry === "string") {
        if (entry.trim()) raw.push(entry.trim());
      } else if (entry && typeof entry === "object" && (entry as { kind?: unknown }).kind === "serverSelectionPreview") {
        const parsed = marker(entry as Record<string, unknown>);
        if (!parsed.ok) return parsed;
      } else if (entry && typeof entry === "object" && typeof (entry as { id?: unknown }).id === "string"
          && (entry as { id: string }).id.trim()) {
        raw.push((entry as { id: string }).id.trim());
      } else if (entry && typeof entry === "object") {
        return { ok: false, issue: "customer.invalid-value" };
      }
    }
  } else if (value && typeof value === "object") {
    if ((value as { kind?: unknown }).kind === "serverSelectionPreview") {
      const parsed = marker(value as Record<string, unknown>);
      if (!parsed.ok) return parsed;
    } else {
      const id = (value as { id?: unknown }).id;
      if (typeof id === "string" && id.trim()) raw.push(id.trim());
      else return { ok: false, issue: "customer.invalid-value" };
    }
  } else if (typeof value === "string" && value.trim()) {
    raw.push(value.trim());
  }
  const ids = [...new Set(raw)];
  if (ids.length === 0 && !selectAll) return { ok: false, issue: "customer.empty-values" };
  return selectAll ? { ok: true, ids, selectAll, selectAllCount } : { ok: true, ids };
}

function audienceRuleValues(rule: PreviewCustomerRule): { ok: true; ids: string[] } | { ok: false; issue: string } {
  const extracted = customerRuleValues(rule.value);
  if (!extracted.ok) return extracted;
  if (extracted.selectAll) return { ok: false, issue: "customer.select-all-unsupported" };
  if (extracted.ids.some(id => !isGuid(id))) return { ok: false, issue: "customer.audience-reference-required" };
  return { ok: true, ids: extracted.ids.map(id => id.toLowerCase()) };
}

function directRuleValues(rule: PreviewCustomerRule, side: CampaignCustomerSide): ExtractedRuleValues {
  if (isOperationalCustomerSelectionReference(rule.value)) {
    const parsed = parseCustomerSelectionReference(rule.value, {
      side, criterionId: directCriterionId(rule.id, side),
    });
    if (!parsed.ok) return parsed;
    const matching = parsed.reference.staged?.matching;
    return {
      ok: true,
      ids: [],
      reference: parsed.reference,
      ...(matching ? { selectAll: matching.filterSnapshot, selectAllCount: matching.expectedMatchingCount } : {}),
    };
  }
  const extracted = customerRuleValues(rule.value);
  if (!extracted.ok) return extracted;
  if (extracted.ids.some(id => !isGuid(id))) return { ok: false, issue: "customer.customer-identity-required" };
  const ids = extracted.ids.map(id => id.toLowerCase());
  return extracted.selectAll ? { ok: true, ids, selectAll: extracted.selectAll, selectAllCount: extracted.selectAllCount } : { ok: true, ids };
}

class CustomerTreeBuilder {
  readonly nodes: CampaignCustomerTreeNode[] = [];
  readonly issues: CustomerMappingIssue[] = [];
  readonly directCriteria: DirectCustomerCriterion[] = [];
  readonly seenIds = new Set<string>();

  private add(node: CampaignCustomerTreeNode): boolean {
    if (this.nodes.length >= 256) { this.issues.push({ code: "customer.node-limit-exceeded" }); return false; }
    if (this.seenIds.has(node.id)) { this.issues.push({ code: "customer.duplicate-criterion" }); return false; }
    this.seenIds.add(node.id);
    this.nodes.push(node);
    return true;
  }

  private leaves(
    side: CampaignCustomerSide, parentId: string, startSort: number,
    rule: PreviewCustomerRule, ids: readonly string[], kind: "direct_customer" | "membership_level" | "customer_group",
  ): number {
    let sort = startSort;
    const operator: "in" | "not_in" = rule.operator === "notIn" ? "not_in" : "in";
    if (rule.operator !== "in" && rule.operator !== "notIn") {
      this.issues.push({ code: "customer.invalid-operator", ruleId: rule.id });
      return sort;
    }
    if (kind !== "direct_customer" && ids.length > 1) {
      // `in [a,b]` is OR; `notIn [a,b]` is AND of negations.
      const innerId = deterministicGuid("customer-rule-group", rule.id, side);
      if (!this.add({ id: innerId, parentId, side, sortOrder: sort, kind: "group", operator: operator === "in" ? "any" : "all" })) return sort;
      sort += 1;
      let innerSort = 0;
      for (const id of ids) {
        if (!this.add({ id, parentId: innerId, side, sortOrder: innerSort, kind, operator })) break;
        innerSort += 1;
      }
      return sort;
    }
    for (const id of ids) {
      if (!this.add({ id: kind === "direct_customer" ? id : id, parentId, side, sortOrder: sort, kind, operator })) break;
      sort += 1;
    }
    return sort;
  }

  children(
    side: CampaignCustomerSide, parentId: string, startSort: number,
    rules: readonly (PreviewCustomerRule | PreviewCustomerGroup)[],
  ): number {
    let sort = startSort;
    for (const rule of rules) {
      if (isGroup(rule)) {
        if (side === "exclude") { this.issues.push({ code: "customer.exclude-nested-group-unsupported", ruleId: rule.id }); continue; }
        const id = groupId(rule);
        if (rule.not && rule.rules.length > 1) {
          const notId = deterministicGuid("customer-not-group", rule.id);
          if (!this.add({ id: notId, parentId, side, sortOrder: sort, kind: "group", operator: "not" })) continue;
          sort += 1;
          if (!this.add({ id, parentId: notId, side, sortOrder: 0, kind: "group", operator: rule.combinator === "or" ? "any" : "all" })) continue;
          this.children(side, id, 0, rule.rules);
        } else {
          const operator = rule.not ? "not" : rule.combinator === "or" ? "any" : "all";
          if (!this.add({ id, parentId, side, sortOrder: sort, kind: "group", operator })) continue;
          sort += 1;
          this.children(side, id, 0, rule.rules);
        }
        continue;
      }
      if (rule.field === CUSTOMER_TREE_FIELD_NAMES.customerPartyId) {
        const values = directRuleValues(rule, side);
        if (!values.ok) { this.issues.push({ code: values.issue, ruleId: rule.id }); continue; }
        if (side === "exclude" && rule.operator !== "in") { this.issues.push({ code: "customer.exclude-negation-unsupported", ruleId: rule.id }); continue; }
        if (rule.operator !== "in" && rule.operator !== "notIn") { this.issues.push({ code: "customer.invalid-operator", ruleId: rule.id }); continue; }
        const criterionId = directCriterionId(rule.id, side);
        if (!this.add({ id: criterionId, parentId, side, sortOrder: sort, kind: "direct_customer", operator: rule.operator === "notIn" ? "not_in" : "in" })) continue;
        sort += 1;
        this.directCriteria.push({
          criterionId, operator: rule.operator === "notIn" ? "not_in" : "in", side, customerIds: values.ids,
          ...(values.reference ? { reference: values.reference } : {}),
          ...(values.selectAll ? { selectAll: values.selectAll, selectAllCount: values.selectAllCount } : {}),
        });
        continue;
      }
      if (rule.field === CUSTOMER_TREE_FIELD_NAMES.membershipTier || rule.field === CUSTOMER_TREE_FIELD_NAMES.customerSegment) {
        const values = audienceRuleValues(rule);
        if (!values.ok) { this.issues.push({ code: values.issue, ruleId: rule.id }); continue; }
        if (side === "exclude" && rule.operator !== "in") { this.issues.push({ code: "customer.exclude-negation-unsupported", ruleId: rule.id }); continue; }
        const kind = rule.field === CUSTOMER_TREE_FIELD_NAMES.membershipTier ? "membership_level" : "customer_group";
        sort = this.leaves(side, parentId, sort, rule, values.ids, kind);
        continue;
      }
      this.issues.push({ code: "customer.unsupported-field", ruleId: rule.id });
    }
    return sort;
  }
}

/** Forward mapping: approved customer target to the server customer tree definition. */
export function mapPreviewCustomerTarget(target: PreviewCustomerTarget): CustomerMappingResult {
  const builder = new CustomerTreeBuilder();
  const include = target.include as unknown as PreviewCustomerGroup;
  const exclude = target.exclude as unknown as PreviewCustomerGroup;

  if (include.not || include.combinator === "or") {
    const id = rootId("include", include.id);
    const operator = include.not ? "not" : "any";
    if (include.not && include.rules.length > 1) {
      // `not` is unary server-side; wrap the multi-child group in one not root.
      builder.nodes.push({ id, parentId: null, side: "include", sortOrder: 0, kind: "group", operator: "not" });
      builder.seenIds.add(id);
      const innerId = deterministicGuid("customer-root-inner", "include");
      builder.nodes.push({ id: innerId, parentId: id, side: "include", sortOrder: 0, kind: "group", operator: include.combinator === "or" ? "any" : "all" });
      builder.seenIds.add(innerId);
      builder.children("include", innerId, 0, include.rules);
    } else {
      builder.nodes.push({ id, parentId: null, side: "include", sortOrder: 0, kind: "group", operator });
      builder.seenIds.add(id);
      builder.children("include", id, 0, include.rules);
    }
  } else {
    const id = rootId("include", include.id);
    builder.nodes.push({ id, parentId: null, side: "include", sortOrder: 0, kind: "group", operator: "all" });
    builder.seenIds.add(id);
    builder.children("include", id, 0, include.rules);
  }
  if (builder.nodes.length > 256) builder.issues.push({ code: "customer.node-limit-exceeded" });

  const excludeId = rootId("exclude", exclude.id);
  if (builder.seenIds.has(excludeId)) builder.issues.push({ code: "customer.duplicate-criterion" });
  else {
    builder.seenIds.add(excludeId);
    builder.nodes.push({ id: excludeId, parentId: null, side: "exclude", sortOrder: 0, kind: "group", operator: "any" });
    if (exclude.not) builder.issues.push({ code: "customer.exclude-negation-unsupported" });
    else if (exclude.combinator === "and" && exclude.rules.length > 1) builder.issues.push({ code: "customer.exclude-combinator-unsupported" });
    else builder.children("exclude", excludeId, 0, exclude.rules);
  }

  if (builder.nodes.length > 256) builder.issues.push({ code: "customer.node-limit-exceeded" });
  if (builder.issues.length > 0) return { ok: false, issues: builder.issues };
  const definition: CampaignCustomerTreeDefinition = {
    mode: target.mode === "selected" ? "selected" : "all",
    nodes: builder.nodes,
  };
  return { ok: true, definition, directCriteria: builder.directCriteria };
}

/* ————————————————————— reverse mapping ————————————————————— */

export type ReverseCustomerContext = {
  committed?: ReadonlyMap<string, CampaignCustomerCommitted> | null;
  campaignId?: string;
  campaignRevision?: number;
  actorKey?: string;
  ownerKey?: string;
};

function previewValue(ids: readonly string[]): unknown {
  return ids.length === 1 ? ids[0] : [...ids];
}

/** Reverse mapping: server customer tree definition to the approved preview customer target. */
export function fromServerCustomerTree(
  definition: CampaignCustomerTreeDefinition | null,
  context: ReverseCustomerContext = {},
): PreviewCustomerTarget {
  const byParent = new Map<string, CampaignCustomerTreeNode[]>();
  const roots = new Map<CampaignCustomerSide, CampaignCustomerTreeNode>();
  for (const node of definition?.nodes ?? []) {
    if (node.parentId === null) roots.set(node.side, node);
    else {
      const list = byParent.get(node.parentId) ?? [];
      list.push(node);
      byParent.set(node.parentId, list);
    }
  }
  for (const list of byParent.values()) list.sort((a, b) => a.sortOrder - b.sortOrder || a.id.localeCompare(b.id));
  const buildGroup = (node: CampaignCustomerTreeNode): PreviewCustomerGroup => {
    const children = byParent.get(node.id) ?? [];
    const operator = node.kind === "group" ? node.operator : "all";
    if (operator === "not") {
      const inner = children.map(child => child.kind === "group" ? buildGroup(child) : buildRule(child));
      return { id: node.id, combinator: "and", not: true, rules: inner };
    }
    return { id: node.id, combinator: operator === "any" ? "or" : "and", not: false, rules: children.map(child => child.kind === "group" ? buildGroup(child) : buildRule(child)) };
  };
  const buildRule = (node: CampaignCustomerTreeNode): PreviewCustomerRule | PreviewCustomerGroup => {
    if (node.kind === "group") return buildGroup(node);
    const operator = node.operator === "not_in" ? "notIn" : "in";
    if (node.kind === "direct_customer") {
      const entry = context.committed?.get(node.id);
      if (!entry || entry.side !== node.side || entry.criterionId.toLowerCase() !== node.id.toLowerCase()
          || !context.campaignId || !context.actorKey || !context.ownerKey
          || (context.campaignRevision !== undefined && entry.campaignRevision !== context.campaignRevision)) {
        throw new RangeError("customer.reference-unavailable");
      }
      const intentionallyEmpty = entry.memberCount === 0;
      const reference: OperationalCustomerSelectionReference = {
        kind: "operationalSelection",
        campaignId: context.campaignId.toLowerCase(),
        campaignRevision: entry.campaignRevision,
        actorKey: context.actorKey,
        ownerKey: context.ownerKey,
        side: node.side,
        criterionId: node.id.toLowerCase(),
        selectionSetId: entry.selectionSetId ? entry.selectionSetId.toLowerCase() : null,
        setRevision: entry.setRevision,
        memberCount: entry.memberCount,
        loadState: intentionallyEmpty ? "loaded" : "unloaded",
        intentionallyEmpty,
      };
      return { id: node.id, field: CUSTOMER_TREE_FIELD_NAMES.customerPartyId, operator, value: reference };
    }
    return {
      id: node.id,
      field: node.kind === "membership_level" ? CUSTOMER_TREE_FIELD_NAMES.membershipTier : CUSTOMER_TREE_FIELD_NAMES.customerSegment,
      operator, value: previewValue([node.id]),
    };
  };
  const emptyGroup = (id: string): PreviewCustomerGroup => ({ id, combinator: "and", not: false, rules: [] });
  const includeRoot = roots.get("include");
  const excludeRoot = roots.get("exclude");
  const include = includeRoot ? buildGroup(includeRoot) : emptyGroup("customer-include");
  const exclude = excludeRoot ? buildGroup(excludeRoot) : { id: "customer-exclude", combinator: "or", not: false, rules: [] };
  return {
    mode: definition?.mode === "selected" ? "selected" : "all",
    include: include as unknown as PreviewCustomerTarget["include"],
    exclude: exclude as unknown as PreviewCustomerTarget["exclude"],
  };
}

export type { CampaignCustomerSelectionCommit };
