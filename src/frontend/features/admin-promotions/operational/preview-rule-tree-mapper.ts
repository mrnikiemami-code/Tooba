/**
 * Combines the rule condition tree and rule item scope into the single server-owned condition tree
 * the Host persists per promotion: root group("all") with exactly two children — the scope node
 * followed by the mapped condition root — and splits it back on read.
 */
import type { CampaignConditionNode, CampaignConditionReplacementNode } from "../api/campaign-condition-api.ts";
import type { PreviewReward } from "../approved/preview-model-rewards.ts";
import type { PreviewConditionNode } from "../approved/preview-model-conditions.ts";
import { previewEmptyItemScope, type PreviewItemScope } from "../approved/preview-model-item-scope.ts";
import { fromServerConditionNodeLenient, mapPreviewConditionTree } from "./preview-condition-mapper.ts";
import {
  fromServerScopeNode,
  mapPreviewItemScope,
  type ReverseScopeContext,
  type ScopeMappingIssue,
  type ScopeSetMembers,
} from "./preview-scope-mapper.ts";

export type RuleTreeIssue = { code: string; nodeId?: string };

export type RuleTreeMappingInput = {
  condition: PreviewConditionNode;
  itemScope?: PreviewItemScope | null;
  rule: { rewards: readonly PreviewReward[] };
  currency: string;
  ownerSellerId?: string | null;
  members?: ScopeSetMembers | null;
};

export type RuleTreeMappingResult =
  | { ok: true; root: CampaignConditionReplacementNode; nodeCount: number; depth: number }
  | { ok: false; issues: RuleTreeIssue[] };

const MAX_SERVER_DEPTH = 8;
const MAX_SERVER_NODES = 256;

function countNodes(node: CampaignConditionReplacementNode): number {
  return 1 + (node.children ?? []).reduce((sum, child) => sum + countNodes(child), 0);
}

function maxDepthOf(node: CampaignConditionReplacementNode, depth: number): number {
  return Math.max(depth, ...(node.children ?? []).map(child => maxDepthOf(child, depth + 1)));
}

/** Forward mapping: approved condition tree plus item scope to the persisted replacement tree. */
export function mapPreviewRuleTree(input: RuleTreeMappingInput): RuleTreeMappingResult {
  const condition = mapPreviewConditionTree(input.condition);
  if (!condition.ok) return { ok: false, issues: condition.issues.map(issue => ({ ...issue })) };
  if (condition.depth > MAX_SERVER_DEPTH - 1) {
    return { ok: false, issues: [{ code: "condition.depth-exceeded" }] };
  }
  const scope = mapPreviewItemScope({
    scope: input.itemScope ?? previewEmptyItemScope(),
    rule: input.rule,
    currency: input.currency,
    ownerSellerId: input.ownerSellerId,
    members: input.members,
  });
  if (!scope.ok) return { ok: false, issues: scope.issues.map(issue => ({ ...issue })) };
  if (scope.maxDepth > MAX_SERVER_DEPTH - 1) {
    return { ok: false, issues: [{ code: "scope.depth-exceeded" }] };
  }
  const root: CampaignConditionReplacementNode = {
    groupOperator: "all",
    targetFact: null,
    comparisonOperator: null,
    includeDescendants: false,
    scalar: null,
    referenceSet: null,
    qualifyingQuantity: null,
    children: [scope.node, condition.root],
  };
  const nodeCount = countNodes(root);
  if (nodeCount > MAX_SERVER_NODES) return { ok: false, issues: [{ code: "condition.node-limit-exceeded" }] };
  return { ok: true, root, nodeCount, depth: maxDepthOf(root, 1) };
}

export type RuleTreeRead = {
  root: CampaignConditionNode;
  children: ReadonlyMap<string, readonly CampaignConditionNode[]>;
  members: ReadonlyMap<string, readonly string[]>;
  labelOf?: (id: string) => string;
};

export type RuleTreeReverseResult = {
  condition: PreviewConditionNode;
  itemScope: PreviewItemScope;
  issues: RuleTreeIssue[];
};

function orderedChildren(children: ReadonlyMap<string, readonly CampaignConditionNode[]>, parentId: string): readonly CampaignConditionNode[] {
  return [...(children.get(parentId) ?? [])].sort((a, b) => a.sortOrder - b.sortOrder || a.nodeId.localeCompare(b.nodeId));
}

/** Reverse mapping: persisted condition tree back to approved condition tree and item scope. */
export function fromServerRuleTree(tree: RuleTreeRead): RuleTreeReverseResult {
  const context: ReverseScopeContext = { children: tree.children, members: tree.members, labelOf: tree.labelOf };
  const root = tree.root;
  const topChildren = root.nodeKind === "group" && root.groupOperator === "all" ? orderedChildren(tree.children, root.nodeId) : [];
  if (topChildren.length === 2 && topChildren[0]!.nodeKind === "group" && topChildren[0]!.groupOperator !== null) {
    const scopeNode = topChildren[0]!;
    const conditionNode = topChildren[1]!;
    const scope = fromServerScopeNode(scopeNode, context);
    const condition = fromServerConditionNodeLenient(conditionNode, {
      children: tree.children,
      members: tree.members,
      labelOf: tree.labelOf,
    });
    return {
      condition: condition.tree,
      itemScope: scope.scope,
      issues: [
        ...scope.issues.map((issue: ScopeMappingIssue) => ({ code: issue.code })),
        ...condition.issues.map(issue => ({ ...issue })),
      ],
    };
  }
  const condition = fromServerConditionNodeLenient(root, {
    children: tree.children,
    members: tree.members,
    labelOf: tree.labelOf,
  });
  return {
    condition: condition.tree,
    itemScope: previewEmptyItemScope(),
    issues: [{ code: "scope.legacy-tree-without-scope" }, ...condition.issues.map(issue => ({ ...issue }))],
  };
}
