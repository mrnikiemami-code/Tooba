"use client";

import type { ReactNode } from "react";
import { Plus, Trash2 } from "lucide-react";
import { Badge, Button, Checkbox, Select } from "../primitives/core";
import { cn } from "../cn";
import { legacyResourceLocaleForCulture } from "../../lib/i18n/locale.ts";
import {
  appConditionTreeAddChild,
  appConditionTreeCount,
  appConditionTreeDepth,
  appConditionTreeRemoveNode,
  appConditionTreeReplaceNode,
  appConditionTreeSetOperator,
  appConditionTreeToggleNot,
} from "./condition-tree.ts";
import type {
  AppConditionTreeCondition,
  AppConditionTreeGroup,
  AppConditionTreeNode,
} from "./condition-types.ts";

export type AppConditionBuilderLabels = {
  all: string;
  allShort: string;
  any: string;
  anyShort: string;
  not: string;
  notToggle: string;
  condition: string;
  addGroup: string;
  removeGroup: string;
  removeCondition: string;
  emptyGroupTitle: string;
  emptyGroupHint: string;
  connectorAll: string;
  connectorAny: string;
  limitReached: string;
  itemCount: (count: number) => string;
  combinationLabel?: string;
};

export type AppConditionBuilderEditorProps<TValue> = {
  value: TValue;
  onChange: (value: TValue) => void;
  depth: number;
  disabled: boolean;
  /**
   * The condition type is chosen once in the add workflow and is immutable afterwards.
   * Editors must edit parameters only; changing the type requires deleting and re-adding.
   */
  typeLocked: true;
};

export type AppConditionBuilderAddProps<TValue> = {
  disabled: boolean;
  onAdd: (condition: AppConditionTreeCondition<TValue>) => void;
  /** Atomic bounded insertion for owner-reference pickers. */
  onAddNodes: (nodes: readonly AppConditionTreeNode<TValue>[]) => void;
  remainingNodes: number;
  canAddNested: boolean;
  singleChild: boolean;
};

export type AppConditionBuilderProps<TValue> = {
  value: AppConditionTreeGroup<TValue>;
  onChange: (value: AppConditionTreeGroup<TValue>) => void;
  /** Legacy resource key for preview callers only; registry callers supply culture and direction. */
  locale?: "fa" | "en";
  culture?: string;
  /** Registry-owned direction for callers with active language metadata. */
  direction?: "rtl" | "ltr";
  testId: string;
  labels: AppConditionBuilderLabels;
  renderConditionLabel: (value: TValue, locale: "fa" | "en") => string;
  /** Leaf-specific operators are placed in the shared compact header. */
  renderConditionOperator?: (props: AppConditionBuilderEditorProps<TValue>) => ReactNode;
  renderConditionEditor: (props: AppConditionBuilderEditorProps<TValue>) => ReactNode;
  renderAddCondition: (props: AppConditionBuilderAddProps<TValue>) => ReactNode;
  createGroupId: () => string;
  maxDepth?: number;
  maxNodes?: number;
  allowGroups?: boolean;
  allowNegation?: boolean;
  allowOperatorChange?: boolean;
  disabled?: boolean;
};

/** Two choices are visible directly; larger domains preserve all operators in a compact select. */
export function AppConditionOperator<T extends string>({ value, options, label, disabled = false, onChange, testId }: {
  value: T;
  options: readonly { value: T; label: string }[];
  label: string;
  disabled?: boolean;
  onChange: (value: T) => void;
  testId?: string;
}) {
  if (options.length === 0) return null;
  if (options.length === 2 && options.some(option => option.value === value)) {
    return (
      <div role="group" aria-label={label} data-testid={testId}
        className="inline-flex min-w-0 max-w-full flex-wrap gap-1 rounded-lg border border-border bg-surface p-1">
        {options.map(option => (
          <Button key={option.value} type="button" tone={value === option.value ? "primary" : "secondary"}
            className="min-h-9 min-w-0 whitespace-normal px-3 text-xs"
            aria-pressed={value === option.value} disabled={disabled}
            data-condition-operator-value={option.value}
            onClick={() => { if (!disabled && value !== option.value) onChange(option.value); }}>
            {option.label}
          </Button>
        ))}
      </div>
    );
  }
  return (
    <Select aria-label={label} title={label} value={value} disabled={disabled} data-testid={testId}
      className="min-h-10 w-auto max-w-full min-w-0 text-xs"
      onChange={event => {
        const option = options.find(item => item.value === event.target.value);
        if (!disabled && option) onChange(option.value);
      }}>
      {!options.some(option => option.value === value) && <option value={value} disabled>{value}</option>}
      {options.map(option => <option key={option.value} value={option.value}>{option.label}</option>)}
    </Select>
  );
}

function groupTone(operator: "all" | "any" | "not", depth: number): string {
  if (operator === "not") return "border-danger/40 bg-danger/5";
  if (operator === "any") return "border-success/40 bg-success/5";
  return depth === 1 ? "border-primary/30 bg-surface" : "border-primary/40 bg-primary/5";
}

function Connector({ label, operator }: { label: string; operator: "all" | "any" }) {
  return (
    <div className="flex min-w-0 items-center gap-2 py-1 ps-3" aria-hidden="true">
      <span className={cn(
        "inline-flex min-w-9 shrink-0 items-center justify-center rounded-full border px-2 py-0.5 text-[11px] font-bold",
        operator === "all"
          ? "border-primary/30 bg-primary/10 text-primary"
          : "border-success/30 bg-success/10 text-success",
      )}>
        {label}
      </span>
      <span className="h-px min-w-0 flex-1 bg-border/70" />
    </div>
  );
}

export function AppConditionBuilder<TValue>({
  value,
  onChange,
  locale: resourceLocale,
  culture = resourceLocale === "en" ? "en-US" : "fa-IR",
  direction,
  testId,
  labels,
  renderConditionLabel,
  renderConditionOperator,
  renderConditionEditor,
  renderAddCondition,
  createGroupId,
  maxDepth = 8,
  maxNodes = 256,
  allowGroups = true,
  allowNegation = true,
  allowOperatorChange = true,
  disabled = false,
}: AppConditionBuilderProps<TValue>) {
  const locale = legacyResourceLocaleForCulture(culture);
  const nodeCount = appConditionTreeCount(value);

  const replace = (nodeId: string, next: AppConditionTreeNode<TValue>) => {
    onChange(appConditionTreeReplaceNode(value, nodeId, next));
  };

  const renderNode = (
    node: AppConditionTreeNode<TValue>,
    depth: number,
    isRoot: boolean,
  ): ReactNode => {
    if (node.kind === "condition") {
      const editorProps: AppConditionBuilderEditorProps<TValue> = {
        value: node.value,
        onChange: next => { if (!disabled) replace(node.id, { ...node, value: next }); },
        depth, disabled, typeLocked: true,
      };
      const operator = renderConditionOperator?.(editorProps);
      return (
        <article
          className="min-w-0 rounded-xl border border-border/80 bg-surface p-3"
          data-testid={testId + "-condition-" + node.id}
          data-condition-depth={depth}
          data-condition-type-locked=""
        >
          <header className="mb-2 flex min-w-0 flex-wrap items-center gap-2 border-b border-border/70 pb-2" data-condition-header="">
            <div className="flex min-w-0 flex-1 items-center gap-2">
              <Badge tone="neutral">{labels.condition}</Badge>
              <span className="min-w-0 break-words text-sm font-semibold text-foreground">
                {renderConditionLabel(node.value, locale)}
              </span>
            </div>
            {operator != null && <div className="order-last flex basis-full min-w-0 max-w-full flex-wrap items-center sm:order-none sm:basis-auto" data-condition-operator="">{operator}</div>}
            <Button
              type="button"
              tone="ghost"
              className="min-h-9 min-w-9 px-2 text-danger"
              aria-label={labels.removeCondition}
              title={labels.removeCondition}
              disabled={disabled}
              onClick={() => onChange(appConditionTreeRemoveNode(value, node.id))}
            >
              <Trash2 size={15} aria-hidden="true" />
            </Button>
          </header>
          <div className="min-w-0">
            {renderConditionEditor(editorProps)}
          </div>
        </article>
      );
    }

    const isNot = node.operator === "not";
    const canAdd = !disabled &&
      depth < maxDepth &&
      nodeCount < maxNodes &&
      (!isNot || node.children.length === 0);
    const canToggleNot = isNot ||
      node.children.length <= 1 ||
      (nodeCount < maxNodes && depth + appConditionTreeDepth(node) <= maxDepth);
    const canAddGroup = canAdd && nodeCount + 1 < maxNodes && depth + 1 < maxDepth;
    const title = node.operator === "all" ? labels.all : node.operator === "any" ? labels.any : labels.not;
    const count = node.children.length;

    const addNodes = (nodes: readonly AppConditionTreeNode<TValue>[]) => {
      if (!canAdd || nodes.length === 0 || (isNot && nodes.length > 1)
          || nodeCount + nodes.reduce((sum, child) => sum + appConditionTreeCount(child), 0) > maxNodes
          || nodes.some(child => depth + appConditionTreeDepth(child) > maxDepth || (!allowGroups && child.kind === "group"))) return;
      const next = nodes.reduce<AppConditionTreeGroup<TValue>>((tree, child) => appConditionTreeAddChild(tree, node.id, child), value);
      onChange(next);
    };

    const addCondition = (condition: AppConditionTreeCondition<TValue>) => addNodes([condition]);

    const addGroup = () => {
      if (!canAddGroup || !allowGroups) return;
      onChange(appConditionTreeAddChild(value, node.id, {
        kind: "group",
        id: createGroupId(),
        operator: "all",
        children: [],
      }));
    };

    const toggleNot = (checked: boolean) => {
      if (disabled || (!isNot && !canToggleNot)) return;
      replace(node.id, appConditionTreeToggleNot(node, checked, createGroupId));
    };

    const setOperator = (operator: "all" | "any") => {
      if (disabled || !allowOperatorChange) return;
      replace(node.id, appConditionTreeSetOperator(node, operator));
    };

    return (
      <section
        className={cn(
          "min-w-0 rounded-xl border-s-4 border p-3 sm:p-4",
          groupTone(node.operator, depth),
        )}
        data-testid={testId + "-group-" + node.id}
        data-condition-depth={depth}
        aria-label={title}
      >
        <header className="flex min-w-0 flex-wrap items-center gap-2">
          <div className="min-w-0 flex-1">
            <div className="flex min-w-0 flex-wrap items-center gap-2">
              <span className={cn(
                "inline-flex max-w-full items-center rounded-full border px-3 py-1 text-xs font-bold",
                node.operator === "all"
                  ? "border-primary/30 bg-primary/10 text-primary"
                  : node.operator === "any"
                    ? "border-success/30 bg-success/10 text-success"
                    : "border-danger/30 bg-danger/10 text-danger",
              )}>
                {title}
              </span>
              <span className="text-[11px] text-muted">{labels.itemCount(count)}</span>
            </div>
          </div>

          <div className="flex min-w-0 flex-wrap items-center gap-2">
            {allowOperatorChange && !isNot ? (
              <div
                className="inline-flex max-w-full flex-wrap gap-1 rounded-lg border border-border/70 bg-surface/80 p-1"
                role="group"
                aria-label={labels.combinationLabel ?? (locale === "fa" ? "نحوه ترکیب موارد" : "How items are combined")}
              >
                <Button
                  type="button"
                  tone={node.operator === "all" ? "primary" : "ghost"}
                  className="min-h-8 px-3 text-xs"
                  aria-pressed={node.operator === "all"}
                  disabled={disabled}
                  onClick={() => setOperator("all")}
                >
                  {labels.allShort}
                </Button>
                <Button
                  type="button"
                  tone={node.operator === "any" ? "primary" : "ghost"}
                  className={cn(
                    "min-h-8 px-3 text-xs",
                    node.operator === "any" && "bg-success text-white",
                  )}
                  aria-pressed={node.operator === "any"}
                  disabled={disabled}
                  onClick={() => setOperator("any")}
                >
                  {labels.anyShort}
                </Button>
              </div>
            ) : null}

            {allowNegation ? (
              <Checkbox
                label={labels.notToggle}
                checked={isNot}
                disabled={disabled || (!isNot && !canToggleNot)}
                onChange={(event) => toggleNot(event.target.checked)}
              />
            ) : null}

            {!isRoot ? (
              <Button
                type="button"
                tone="ghost"
                className="min-h-8 px-2 text-xs text-danger"
                disabled={disabled}
                onClick={() => onChange(appConditionTreeRemoveNode(value, node.id))}
              >
                {labels.removeGroup}
              </Button>
            ) : null}
          </div>
        </header>

        <div className="mt-3 min-w-0 space-y-2">
          {node.children.length === 0 ? (
            <div className="rounded-lg border border-dashed border-border bg-surface/70 px-3 py-4 text-center">
              <p className="text-sm font-medium">{labels.emptyGroupTitle}</p>
              <p className="mt-1 text-xs text-muted">{labels.emptyGroupHint}</p>
            </div>
          ) : (
            node.children.map((child, index) => (
              <div key={child.id} className="min-w-0">
                {index > 0 && !isNot ? (
                  <Connector
                    operator={node.operator === "all" ? "all" : "any"}
                    label={node.operator === "all" ? labels.connectorAll : labels.connectorAny}
                  />
                ) : null}
                {renderNode(child, depth + 1, false)}
              </div>
            ))
          )}
        </div>

        <div className="mt-3 flex min-w-0 flex-wrap items-end gap-2 border-t border-border/60 pt-3">
          <div className="min-w-0 flex-1">
            {renderAddCondition({ onAdd: addCondition, onAddNodes: addNodes, disabled: !canAdd,
              remainingNodes: maxNodes - nodeCount, canAddNested: allowGroups && depth + 2 <= maxDepth, singleChild: isNot })}
          </div>
          {allowGroups ? (
            <Button
              type="button"
              tone="secondary"
              className="min-h-10"
              disabled={!canAddGroup}
              onClick={addGroup}
            >
              <Plus size={15} aria-hidden="true" />
              {labels.addGroup}
            </Button>
          ) : null}
        </div>

        {(depth >= maxDepth || nodeCount >= maxNodes) && !disabled ? (
          <p className="mt-2 text-[11px] text-warning">{labels.limitReached}</p>
        ) : null}
      </section>
    );
  };

  return (
    <div
      className={cn("min-w-0", disabled && "opacity-70")}
      data-testid={testId}
      dir={direction ?? (locale === "fa" ? "rtl" : "ltr")}
      lang={culture}
      aria-disabled={disabled}
    >
      {renderNode(value, 1, true)}
    </div>
  );
}
