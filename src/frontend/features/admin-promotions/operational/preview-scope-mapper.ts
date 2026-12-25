/**
 * Maps the approved rule item scope onto the server-owned condition tree contract and back.
 * The scope is encoded as one condition-tree node (a boolean group) beside the rule condition root;
 * direct selections are authoritative GUID references. Bounded committed sets (≤ MAX_INLINE_SCOPE_SET_MEMBERS)
 * round-trip inline, while larger server-owned sets round-trip by reference (id+revision+count) and are
 * copied server-side — never flattened into the browser or condition leaves (F07). Preview-only shapes
 * return explicit blocking issue codes.
 */
import type {
  CampaignConditionNode,
  CampaignConditionReplacementNode,
  CampaignReferenceSetOperands,
} from "../api/campaign-condition-api.ts";
import { readBundleRevisionOperands, type CampaignBundleRevisionKey } from "../api/campaign-bundle-revisions.ts";
import type { PreviewReward } from "../approved/preview-model-rewards.ts";
import {
  previewEmptyItemScope,
  previewItemScopeDynamicValid,
  previewItemScopeIssues,
  type PreviewItemScope,
  type PreviewItemScopeSelectionRef,
} from "../approved/preview-model-item-scope.ts";
import type { OwnerRef, SelectorGroup, SelectorLeaf, SelectorNode } from "../approved/preview-owner-conditions.ts";
import { isGuid } from "./preview-ids.ts";
import { parseCampaignSalePrice } from "../api/campaign-sale-price.ts";

export type ScopeMappingIssue = { code: string; detail?: string };

/**
 * Bounded committed-set ids for sets small enough to round-trip inline (≤ {@link MAX_INLINE_SCOPE_SET_MEMBERS}).
 * A set above that threshold is intentionally absent here: it round-trips by reference
 * (id+revision+count on `PreviewItemScope.direct`) and its ids are never loaded into the browser.
 */
export type ScopeSetMembers = {
  offerSet?: readonly string[] | null;
  productSet?: readonly string[] | null;
  variantSet?: readonly string[] | null;
  serverSelection?: readonly string[] | null;
};

export type ScopeMappingInput = {
  scope: PreviewItemScope;
  rule: { rewards: readonly PreviewReward[] };
  currency: string;
  ownerSellerId?: string | null;
  members?: ScopeSetMembers | null;
};

export type ScopeMappingResult =
  | { ok: true; node: CampaignConditionReplacementNode; nodeCount: number; maxDepth: number }
  | { ok: false; issues: ScopeMappingIssue[] };

const MAX_REFS_PER_LEAF = 200;
const MAX_NODES = 256;
/**
 * Committed sets at or below this many members round-trip inline (small, bounded, and needed for
 * display); larger sets are preserved by server-owned reference (id+revision+count) and never
 * flattened into the browser or the persisted condition leaves. This is the F07 scale boundary.
 */
export const MAX_INLINE_SCOPE_SET_MEMBERS = 200;

const emptyNode = (): CampaignConditionReplacementNode => ({
  groupOperator: null,
  targetFact: null,
  comparisonOperator: null,
  includeDescendants: false,
  scalar: null,
  referenceSet: null,
  qualifyingQuantity: null,
});

const groupNode = (...children: CampaignConditionReplacementNode[]): CampaignConditionReplacementNode => ({
  ...emptyNode(),
  groupOperator: "all",
  children,
});

const groupWith = (operator: "all" | "any" | "not", children: CampaignConditionReplacementNode[]): CampaignConditionReplacementNode => ({
  ...emptyNode(),
  groupOperator: operator,
  children,
});

const targetLeaf = (fact: string, operator: "eq" | "neq" | "in" | "not_in", ids: string[]): CampaignConditionReplacementNode => ({
  ...emptyNode(),
  targetFact: fact,
  comparisonOperator: operator,
  includeDescendants: false,
  directReferenceIds: ids,
});

const referenceLeaf = (operands: CampaignReferenceSetOperands): CampaignConditionReplacementNode => ({
  ...emptyNode(),
  referenceSet: operands,
});

/** A direct-target leaf that adopts a committed item-scope set by reference instead of inlining ids. */
const adoptedSetLeaf = (fact: string, ref: PreviewItemScopeSelectionRef): CampaignConditionReplacementNode => ({
  ...emptyNode(),
  targetFact: fact,
  comparisonOperator: "in",
  includeDescendants: false,
  selectionSetId: ref.selectionSetId.toLowerCase(),
  selectionSetRevision: ref.setRevision,
  selectionSetMemberCount: ref.memberCount,
});

function toSelectionRef(ref: { selectionSetId: string; setRevision: number; memberCount: number } | null | undefined): PreviewItemScopeSelectionRef | null {
  if (!ref || ref.memberCount <= 0 || !isGuid(ref.selectionSetId) || ref.setRevision < 1) return null;
  return { selectionSetId: ref.selectionSetId.toLowerCase(), setRevision: ref.setRevision, memberCount: ref.memberCount };
}

function chunk<T>(items: readonly T[], size: number): T[][] {
  const result: T[][] = [];
  for (let index = 0; index < items.length; index += size) result.push(items.slice(index, index + size));
  return result;
}

function authoritativeIds(refs: readonly OwnerRef[], issues: ScopeMappingIssue[]): string[] {
  const ids: string[] = [];
  for (const ref of refs) {
    if (!ref || typeof ref.id !== "string" || typeof ref.label !== "string" || !ref.id.trim() || !ref.label.trim()) {
      issues.push({ code: "scope-invalid-reference" });
      continue;
    }
    if (ref.source !== "reference") {
      issues.push({ code: "scope.reference-not-authoritative-guid" });
      continue;
    }
    const id = ref.id.trim();
    if (!isGuid(id)) {
      issues.push({ code: "scope.reference-not-authoritative-guid" });
      continue;
    }
    ids.push(id.toLowerCase());
  }
  return ids;
}

function committedIds(
  members: readonly string[] | null | undefined,
  declaredCount: number,
  issues: ScopeMappingIssue[],
): string[] {
  if (declaredCount <= 0) return [];
  if (!members || members.length !== declaredCount) {
    issues.push({ code: "scope.members-unresolved" });
    return [];
  }
  const ids: string[] = [];
  for (const raw of members) {
    if (!isGuid(raw)) {
      issues.push({ code: "scope.reference-not-authoritative-guid" });
      continue;
    }
    ids.push(raw.toLowerCase());
  }
  return ids;
}

function unionIds(groups: readonly (readonly string[])[]): string[] {
  return [...new Set(groups.flat())];
}

/**
 * Direct selection leaves. Small committed sets and explicit references are unioned inline (bounded
 * and needed for display); a committed set above {@link MAX_INLINE_SCOPE_SET_MEMBERS} is preserved as a
 * single server-owned adoption leaf so a 500k-member scope is never downloaded or flattened into the
 * browser or condition leaves. A source that cannot be expressed as one leaf fails closed.
 */
function directLeaves(direct: PreviewItemScope["direct"], members: ScopeSetMembers | null | undefined, issues: ScopeMappingIssue[], allowBundleOnly = false): CampaignConditionReplacementNode[] {
  const sources: Array<{ fact: string; key: keyof ScopeSetMembers; ids: string[]; ref: PreviewItemScopeSelectionRef | null }> = [
    { fact: "offer_id", key: "offerSet", ids: authoritativeIds(direct.offers, issues), ref: toSelectionRef(direct.offerSet) },
    { fact: "offer_id", key: "serverSelection", ids: [], ref: toSelectionRef(direct.serverSelection) },
    { fact: "product_id", key: "productSet", ids: authoritativeIds(direct.products, issues), ref: toSelectionRef(direct.productSet) },
    { fact: "variant_id", key: "variantSet", ids: authoritativeIds(direct.variants, issues), ref: toSelectionRef(direct.variantSet) },
  ];
  const byFact = new Map<string, typeof sources>();
  for (const source of sources) {
    const list = byFact.get(source.fact) ?? [];
    list.push(source);
    byFact.set(source.fact, list);
  }
  const leaves: CampaignConditionReplacementNode[] = [];
  for (const [fact, factSources] of byFact) {
    const inline = unionIds(factSources.map(source => source.ids));
    const refs = factSources.reduce<Array<{ key: keyof ScopeSetMembers; ref: PreviewItemScopeSelectionRef }>>(
      (acc, source) => { if (source.ref) acc.push({ key: source.key, ref: source.ref }); return acc; }, []);
    const large = refs.filter(entry => entry.ref.memberCount > MAX_INLINE_SCOPE_SET_MEMBERS);
    const small = refs.filter(entry => entry.ref.memberCount <= MAX_INLINE_SCOPE_SET_MEMBERS);
    if (large.length > 0) {
      // A large set is only representable on its own: no second server set, no inline ids, no small set
      // of the same kind. Anything else would silently drop or double-count members, so fail closed.
      if (large.length > 1 || small.length > 0 || inline.length > 0) {
        issues.push({ code: "scope.mixed-set-and-inline" });
        continue;
      }
      leaves.push(adoptedSetLeaf(fact, large[0]!.ref));
      continue;
    }
    // Small committed sets must have their (bounded) ids to round-trip inline; a declared count with
    // missing ids fails closed rather than silently dropping members.
    const inlineSetIds = small.map(entry => committedIds(members?.[entry.key], entry.ref.memberCount, issues));
    const ids = unionIds([inline, ...inlineSetIds]);
    for (const part of chunk(ids, MAX_REFS_PER_LEAF)) leaves.push(targetLeaf(fact, "in", part));
  }
  if (!allowBundleOnly && leaves.length === 0 && !issues.some(issue => issue.code === "scope-empty" || issue.code === "scope-invalid-reference"
      || issue.code === "scope.reference-not-authoritative-guid" || issue.code === "scope.members-unresolved"
      || issue.code === "scope.mixed-set-and-inline")) {
    issues.push({ code: "scope-empty" });
  }
  return leaves;
}

const targetFactBySelectorField: Partial<Record<SelectorLeaf["field"], string>> = {
  product: "product_id",
  variant: "variant_id",
  brand: "brand_id",
  category: "category_id",
  seller: "seller_party_id",
};

function selectionOwnerOperator(operator: SelectorLeaf["operator"]): { owner: "eq" | "neq" | "in" | "not_in" } | null {
  if (operator === "any") return { owner: "in" };
  if (operator === "none") return { owner: "not_in" };
  if (operator === "eq") return { owner: "eq" };
  if (operator === "ne") return { owner: "neq" };
  return null;
}

class DynamicScopeMapper {
  readonly issues: ScopeMappingIssue[] = [];
  count = 0;
  maxDepth = 0;
  private readonly currency: string;
  constructor(currency: string) { this.currency = currency; }

  node(input: SelectorNode, depth: number): CampaignConditionReplacementNode | null {
    if (depth > 8) { this.issues.push({ code: "scope.depth-exceeded" }); return null; }
    this.count += 1;
    if (this.count > MAX_NODES) { this.issues.push({ code: "scope.node-limit-exceeded" }); return null; }
    this.maxDepth = Math.max(this.maxDepth, depth);
    if (input.kind === "group") {
      if (input.children.length === 0) { this.issues.push({ code: "scope.dynamic-invalid-operator" }); return null; }
      if (input.operator === "not" && input.children.length !== 1) { this.issues.push({ code: "scope.dynamic-invalid-operator" }); return null; }
      const children: CampaignConditionReplacementNode[] = [];
      for (const child of input.children) {
        const mapped = this.node(child, depth + 1);
        if (mapped) children.push(mapped);
      }
      return groupWith(input.operator, children);
    }
    return this.leaf(input, depth);
  }

  private leaf(leaf: SelectorLeaf, depth: number): CampaignConditionReplacementNode | null {
    if (leaf.field === "salePrice") {
      const operands = parseCampaignSalePrice({
        operator: leaf.operator, threshold: leaf.from, upperThreshold: leaf.to || null,
        currency: leaf.currency?.id,
      });
      if (!operands || operands.currency !== this.currency || leaf.currency?.source !== "reference"
        || leaf.refs.length !== 0 || leaf.attributeDefinition || leaf.attributeSourceProduct) {
        this.issues.push({ code: "scope-dynamic-invalid" });
        return null;
      }
      return { ...emptyNode(), salePrice: operands };
    }
    if (leaf.field === "attribute") { this.issues.push({ code: "scope.dynamic-attribute-unsupported" }); return null; }
    const operator = selectionOwnerOperator(leaf.operator);
    if (!operator) { this.issues.push({ code: "scope.dynamic-invalid-operator" }); return null; }
    if (leaf.attributeDefinition || leaf.attributeSourceProduct || leaf.currency) {
      this.issues.push({ code: "scope.dynamic-unsupported-operand" });
      return null;
    }
    if (leaf.field === "market" || leaf.field === "currency") {
      const rawIds = authoritativeIds(leaf.refs, this.issues);
      if (rawIds.length === 0) return null;
      const codes = leaf.field === "currency" ? rawIds.map(id => id.toUpperCase()) : rawIds;
      const maxLength = leaf.field === "market" ? 16 : 32;
      if (codes.some(code => !code || code.length > maxLength || code.trim() !== code)) {
        this.issues.push({ code: "scope.invalid-reference-code" });
        return null;
      }
      if (leaf.field === "currency" && codes.some(code => !/^[A-Z]{3}$/.test(code))) {
        this.issues.push({ code: "scope.invalid-reference-code" });
        return null;
      }
      if (new Set(codes).size !== codes.length) { this.issues.push({ code: "scope.invalid-reference-code" }); return null; }
      if ((operator.owner === "eq" || operator.owner === "neq") && codes.length !== 1) {
        this.issues.push({ code: "scope.dynamic-invalid-operator" });
        return null;
      }
      if (codes.length <= MAX_REFS_PER_LEAF) {
        return referenceLeaf({ fact: leaf.field, operator: operator.owner, codes });
      }
      // Chunk oversized code lists without changing the set semantics.
      this.count += Math.ceil(codes.length / MAX_REFS_PER_LEAF) - 1;
      if (this.count > MAX_NODES) { this.issues.push({ code: "scope.node-limit-exceeded" }); return null; }
      const parts = chunk(codes, MAX_REFS_PER_LEAF).map(part => referenceLeaf({ fact: leaf.field, operator: operator.owner, codes: part }));
      return groupWith(operator.owner === "in" ? "any" : "all", parts);
    }
    const fact = targetFactBySelectorField[leaf.field];
    if (!fact) { this.issues.push({ code: "scope.dynamic-unsupported-field" }); return null; }
    const ids = authoritativeIds(leaf.refs, this.issues);
    if (ids.length === 0) return null;
    if (new Set(ids).size !== ids.length) { this.issues.push({ code: "scope.invalid-reference-code" }); return null; }
    if (operator.owner === "eq" || operator.owner === "neq") {
      if (ids.length !== 1) { this.issues.push({ code: "scope.dynamic-invalid-operator" }); return null; }
      return targetLeaf(fact, operator.owner, ids);
    }
    if (ids.length <= MAX_REFS_PER_LEAF) return targetLeaf(fact, operator.owner, ids);
    this.count += Math.ceil(ids.length / MAX_REFS_PER_LEAF) - 1;
    if (this.count > MAX_NODES) { this.issues.push({ code: "scope.node-limit-exceeded" }); return null; }
    const parts = chunk(ids, MAX_REFS_PER_LEAF).map(part => targetLeaf(fact, operator.owner, part));
    return groupWith(operator.owner === "in" ? "any" : "all", parts);
  }
}

/** Forward mapping: approved rule item scope to one server condition-tree node. */
export function mapPreviewItemScope(input: ScopeMappingInput): ScopeMappingResult {
  const { scope } = input;
  if (scope.bundleRevisions?.length && scope.mode !== "direct")
    return { ok: false, issues: [{ code: "scope.bundle-selection-unsupported" }] };
  const previewIssues = previewItemScopeIssues(scope, input.rule, { currency: input.currency, ownerSellerId: input.ownerSellerId });
  if (scope.mode === "none") {
    if (previewIssues.length > 0) return { ok: false, issues: previewIssues.map(code => ({ code })) };
    return { ok: true, node: groupWith("any", []), nodeCount: 1, maxDepth: 1 };
  }
  if (scope.mode === "all") {
    return { ok: true, node: groupNode(), nodeCount: 1, maxDepth: 1 };
  }
  if (scope.mode === "direct") {
    // Fixture-only IDs are never accepted by operational authoring.
    if ((scope.bundleIds?.length ?? 0) > 0)
      return { ok: false, issues: [{ code: "scope.bundle-selection-unsupported" }] };
    const issues: ScopeMappingIssue[] = [];
    const leaves = directLeaves(scope.direct, input.members, issues, (scope.bundleRevisions?.length ?? 0) > 0);
    if (scope.bundleRevisions?.length) {
      const operands = readBundleRevisionOperands({ keys: scope.bundleRevisions });
      if (!operands) return { ok: false, issues: [{ code: "scope.bundle-selection-unsupported" }] };
      leaves.push({ ...emptyNode(), bundleRevisions: operands });
    }
    if (issues.length > 0) return { ok: false, issues };
    const nodeCount = 1 + leaves.reduce((sum, node) => sum + nodeTotal(node), 0);
    if (nodeCount > MAX_NODES) return { ok: false, issues: [{ code: "scope.node-limit-exceeded" }] };
    return { ok: true, node: groupWith("any", leaves), nodeCount, maxDepth: 2 };
  }
  if (!previewItemScopeDynamicValid(scope)) {
    return { ok: false, issues: [{ code: "scope-dynamic-invalid" }] };
  }
  const mapper = new DynamicScopeMapper(input.currency);
  const node = mapper.node(scope.dynamic, 1);
  if (!node || mapper.issues.length > 0) return { ok: false, issues: mapper.issues };
  if (mapper.count > MAX_NODES) return { ok: false, issues: [{ code: "scope.node-limit-exceeded" }] };
  return { ok: true, node, nodeCount: mapper.count, maxDepth: mapper.maxDepth };
}

function nodeTotal(node: CampaignConditionReplacementNode): number {
  return 1 + (node.children ?? []).reduce((sum, child) => sum + nodeTotal(child), 0);
}

/* ————————————————————— reverse mapping ————————————————————— */

export type ReverseScopeContext = {
  children: ReadonlyMap<string, readonly CampaignConditionNode[]>;
  members: ReadonlyMap<string, readonly string[]>;
  labelOf?: (id: string) => string;
};

export type ReverseScopeResult = { scope: PreviewItemScope; issues: ScopeMappingIssue[] };

const reverseSelectorFieldByFact: Record<string, SelectorLeaf["field"]> = {
  product_id: "product",
  variant_id: "variant",
  brand_id: "brand",
  category_id: "category",
  seller_party_id: "seller",
};

function previewLeaf(id: string, field: SelectorLeaf["field"], operator: SelectorLeaf["operator"], refs: OwnerRef[]): SelectorLeaf {
  return { id, kind: "leaf", field, operator, refs, from: "", to: "", currency: null };
}

const emptyDirect = (): PreviewItemScope["direct"] => ({
  offers: [], products: [], variants: [], offerSet: null, productSet: null, variantSet: null, serverSelection: null,
});

function refsOf(ids: readonly string[], labelOf: (id: string) => string): OwnerRef[] {
  return [...new Set(ids)].map(id => ({ id, label: labelOf(id) || id, source: "reference" as const }));
}

function reverseSelectionOperator(operator: string | null): SelectorLeaf["operator"] | null {
  if (operator === "in") return "any";
  if (operator === "not_in") return "none";
  if (operator === "eq") return "eq";
  if (operator === "neq") return "ne";
  return null;
}

function reverseDynamicNode(node: CampaignConditionNode, context: ReverseScopeContext): SelectorNode | null {
  if (node.bundleRevisions != null || node.predicateFact === "bundle_revision") return null;
  if (node.nodeKind === "group" || node.groupOperator !== null) {
    if (node.salePrice || node.productQuantities || node.qualifyingQuantity || node.scalar || node.referenceSet
      || node.predicateFact !== null || node.memberCount !== 0) return null;
    const op = node.groupOperator;
    if (op !== "all" && op !== "any" && op !== "not") return null;
    const children = context.children.get(node.nodeId) ?? [];
    const mapped: SelectorNode[] = [];
    for (const child of children) {
      const built = reverseDynamicNode(child, context);
      if (!built) return null;
      mapped.push(built);
    }
    if (op === "not" && mapped.length !== 1) return null;
    const group: SelectorGroup = { id: node.nodeId, kind: "group", operator: op, children: mapped };
    return group;
  }
  if (node.salePrice) {
    const price = parseCampaignSalePrice(node.salePrice);
    if (!price || node.nodeKind !== "predicate" || node.predicateFact !== "offer_sale_price"
      || node.comparisonOperator !== price.operator || node.includeDescendants || node.memberCount !== 0
      || node.selectionSetId !== null || node.selectionSetRevision !== null || node.adoptedItemScopeSetId
      || node.scalar || node.referenceSet || node.qualifyingQuantity || node.productQuantities
      || (context.children.get(node.nodeId)?.length ?? 0) !== 0) return null;
    return { ...previewLeaf(node.nodeId, "salePrice", price.operator, []),
      from: price.threshold, to: price.upperThreshold ?? "",
      currency: { id: price.currency, label: context.labelOf?.(price.currency) || price.currency, source: "reference" } };
  }
  if (node.qualifyingQuantity || node.scalar || node.productQuantities) return null;
  if (node.referenceSet) {
    const s = node.referenceSet;
    if (s.fact !== "market" && s.fact !== "currency") return null;
    const operator = reverseSelectionOperator(s.operator);
    if (!operator) return null;
    const codes = s.codes ?? [];
    if (codes.length === 0) return null;
    return previewLeaf(node.nodeId, s.fact, operator, refsOf(codes, context.labelOf ?? (id => id)));
  }
  if (node.predicateFact) {
    const field = reverseSelectorFieldByFact[node.predicateFact];
    if (!field) return null;
    const operator = reverseSelectionOperator(node.comparisonOperator);
    if (!operator) return null;
    const ids = context.members.get(node.nodeId) ?? [];
    if (ids.length === 0 || ids.length !== node.memberCount || (field === "category" && node.includeDescendants)) return null;
    return previewLeaf(node.nodeId, field, operator, refsOf(ids, context.labelOf ?? (id => id)));
  }
  return null;
}

/** True when the node is exactly a union of explicit in-list references on offer/product/variant facts. */
function directScopeOf(node: CampaignConditionNode, context: ReverseScopeContext): PreviewItemScope | null {
  if (node.nodeKind !== "group" || node.groupOperator !== "any") return null;
  const children = context.children.get(node.nodeId) ?? [];
  const direct = emptyDirect();
  let bundleRevisions: CampaignBundleRevisionKey[] | undefined;
  for (const child of children) {
    if (child.nodeKind === "group" || child.groupOperator !== null || child.predicateFact === null) return null;
    if (child.comparisonOperator !== "in" || child.includeDescendants || child.salePrice || child.productQuantities
      || child.qualifyingQuantity || child.scalar || child.referenceSet) return null;
    if (child.predicateFact === "bundle_revision") {
      const operands = readBundleRevisionOperands(child.bundleRevisions);
      if (bundleRevisions || !operands || child.memberCount !== 0 || child.selectionSetId != null
        || child.selectionSetRevision != null || child.adoptedItemScopeSetId != null
        || (context.children.get(child.nodeId)?.length ?? 0) > 0) return null;
      bundleRevisions = operands.keys;
      continue;
    }
    if (child.bundleRevisions != null) return null;
    const slot = child.predicateFact === "offer_id" ? "offerSet"
      : child.predicateFact === "product_id" ? "productSet"
      : child.predicateFact === "variant_id" ? "variantSet" : null;
    if (!slot) return null;
    // Large committed sets round-trip by reference (id+revision+count); their ids are never downloaded.
    if (child.memberCount > MAX_INLINE_SCOPE_SET_MEMBERS) {
      if (!child.adoptedItemScopeSetId || !child.selectionSetRevision) return null;
      const existing = direct[slot];
      if (existing) return null; // one server-owned set per kind
      direct[slot] = { selectionSetId: child.adoptedItemScopeSetId, setRevision: child.selectionSetRevision, memberCount: child.memberCount };
      continue;
    }
    const ids = context.members.get(child.nodeId) ?? [];
    if (ids.length !== child.memberCount) return null;
    if (child.predicateFact === "offer_id") direct.offers.push(...refsOf(ids, context.labelOf ?? (id => id)));
    else if (child.predicateFact === "product_id") direct.products.push(...refsOf(ids, context.labelOf ?? (id => id)));
    else if (child.predicateFact === "variant_id") direct.variants.push(...refsOf(ids, context.labelOf ?? (id => id)));
    else return null;
  }
  return {
    mode: "direct",
    direct,
    ...(bundleRevisions ? { bundleRevisions } : {}),
    dynamic: { id: "item-scope-root", kind: "group", operator: "all", children: [] },
  };
}

/** Reverse mapping: one server scope node back to the approved rule item scope. */
export function fromServerScopeNode(node: CampaignConditionNode, context: ReverseScopeContext): ReverseScopeResult {
  if (node.nodeKind === "group" && (node.bundleRevisions || node.salePrice || node.productQuantities || node.qualifyingQuantity
    || node.scalar || node.referenceSet || node.predicateFact !== null))
    return { scope: previewEmptyItemScope(), issues: [{ code: "scope.unsupported-server-scope" }] };
  if (node.nodeKind === "group" && node.groupOperator === "all") {
    const children = context.children.get(node.nodeId) ?? [];
    if (children.length === 0) {
      return { scope: { mode: "all", direct: emptyDirect(), dynamic: { id: "item-scope-root", kind: "group", operator: "all", children: [] } }, issues: [] };
    }
  }
  if (node.nodeKind === "group" && node.groupOperator === "any") {
    const children = context.children.get(node.nodeId) ?? [];
    if (children.length === 0) {
      return { scope: { mode: "none", direct: emptyDirect(), dynamic: { id: "item-scope-root", kind: "group", operator: "all", children: [] } }, issues: [] };
    }
    const direct = directScopeOf(node, context);
    if (direct) return { scope: direct, issues: [] };
  }
  const dynamic = reverseDynamicNode(node, context);
  if (dynamic && dynamic.kind === "group") {
    return { scope: { mode: "dynamic", direct: emptyDirect(), dynamic }, issues: [] };
  }
  return { scope: previewEmptyItemScope(), issues: [{ code: "scope.unsupported-server-scope" }] };
}
