import type { AppCategoryTreeNode } from "../../../design-system";
import type { CategoryTreeNodeDto, CategoryPublicationStatus } from "../catalog-category-api.ts";

export function toTreeNodes(rows: CategoryTreeNodeDto[]): AppCategoryTreeNode[] {
  return rows.map((r) => ({
    id: r.id,
    parentId: r.parentId,
    name: r.name,
    slug: r.slug,
    status: r.status,
    sortOrder: r.sortOrder,
    isVisible: r.isVisible,
    hasChildren: r.hasChildren,
    productCount: r.productCount,
  }));
}

/** برچسب وضعیت فقط برای workspace — درخت را تغییر نمی‌دهد. */
export function workspaceStatusLabel(status: CategoryPublicationStatus): string {
  if (status === "Draft") return "پیش‌نویس";
  if (status === "Published") return "منتشرشده";
  return "بایگانی‌شده";
}

export function statusBadgeClass(status: CategoryPublicationStatus): string {
  if (status === "Published") return "bg-emerald-50 text-emerald-700 border-emerald-200";
  if (status === "Archived") return "bg-slate-50 text-slate-600 border-slate-200";
  return "bg-amber-50 text-amber-800 border-amber-200";
}

export function collectDescendantIds(nodes: AppCategoryTreeNode[], rootId: string): Set<string> {
  const byParent = new Map<string | null, string[]>();
  for (const n of nodes) {
    const list = byParent.get(n.parentId) ?? [];
    list.push(n.id);
    byParent.set(n.parentId, list);
  }
  const out = new Set<string>();
  const stack = [...(byParent.get(rootId) ?? [])];
  while (stack.length) {
    const id = stack.pop()!;
    if (out.has(id)) continue;
    out.add(id);
    for (const child of byParent.get(id) ?? []) stack.push(child);
  }
  return out;
}

