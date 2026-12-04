import type {
  AppConditionTreeCondition,
  AppConditionTreeGroup,
  AppConditionTreeNode,
  AppConditionTreeOperator,
} from "./condition-types.ts";

export function appConditionTreeCount<TValue>(node: AppConditionTreeNode<TValue>): number {
  if (node.kind === "condition") return 1;
  return 1 + node.children.reduce((count, child) => count + appConditionTreeCount(child), 0);
}

export function appConditionTreeDepth<TValue>(node: AppConditionTreeNode<TValue>): number {
  if (node.kind === "condition") return 1;
  return 1 + Math.max(0, ...node.children.map(appConditionTreeDepth));
}

export function appConditionTreeAddChild<TValue>(
  root: AppConditionTreeGroup<TValue>,
  parentId: string,
  child: AppConditionTreeNode<TValue>,
): AppConditionTreeGroup<TValue> {
  if (root.id === parentId) {
    if (root.operator === "not" && root.children.length > 0) return root;
    return { ...root, children: [...root.children, child] };
  }
  return {
    ...root,
    children: root.children.map((node) =>
      node.kind === "group" ? appConditionTreeAddChild(node, parentId, child) : node,
    ),
  };
}

export function appConditionTreeReplaceNode<TValue>(
  root: AppConditionTreeGroup<TValue>,
  nodeId: string,
  next: AppConditionTreeNode<TValue>,
): AppConditionTreeGroup<TValue> {
  if (root.id === nodeId) return next.kind === "group" ? next : root;
  return {
    ...root,
    children: root.children.map((node) => {
      if (node.id === nodeId) return next;
      return node.kind === "group" ? appConditionTreeReplaceNode(node, nodeId, next) : node;
    }),
  };
}

/** The root is stable; removing it clears its children rather than removing the tree. */
export function appConditionTreeRemoveNode<TValue>(
  root: AppConditionTreeGroup<TValue>,
  nodeId: string,
): AppConditionTreeGroup<TValue> {
  if (root.id === nodeId) return { ...root, children: [] };
  return {
    ...root,
    children: root.children
      .filter((node) => node.id !== nodeId)
      .map((node) => node.kind === "group" ? appConditionTreeRemoveNode(node, nodeId) : node),
  };
}

export function appConditionTreeSetOperator<TValue>(
  group: AppConditionTreeGroup<TValue>,
  operator: Exclude<AppConditionTreeOperator, "not">,
): AppConditionTreeGroup<TValue> {
  if (group.operator !== "not") return { ...group, operator };
  const only = group.children[0];
  if (only?.kind === "group" && only.operator !== "not") {
    return { ...group, operator, children: only.children };
  }
  return { ...group, operator, children: group.children };
}

/**
 * Wraps multiple siblings in their previous all/any set before applying NOT.
 * Removing NOT unwraps that set again, preserving the original boolean meaning.
 */
export function appConditionTreeToggleNot<TValue>(
  group: AppConditionTreeGroup<TValue>,
  checked: boolean,
  createGroupId: () => string,
): AppConditionTreeGroup<TValue> {
  if (checked) {
    if (group.operator === "not") return group;
    const inner: AppConditionTreeNode<TValue> | undefined = group.children.length !== 1
      ? {
          kind: "group",
          id: createGroupId(),
          operator: group.operator,
          children: group.children,
        }
      : group.children[0];
    return { ...group, operator: "not", children: inner ? [inner] : [] };
  }

  if (group.operator !== "not") return group;
  const only = group.children[0];
  if (only?.kind === "group" && only.operator !== "not") {
    return { ...group, operator: only.operator, children: only.children };
  }
  return { ...group, operator: "all", children: group.children };
}

export type AppConditionTreeLeaf<TValue> = AppConditionTreeCondition<TValue>;
