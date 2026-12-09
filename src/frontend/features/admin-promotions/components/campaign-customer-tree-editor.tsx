"use client";

import { useId, useMemo, useState, type KeyboardEvent } from "react";
import { AppConditionBuilder, Button, Select, type AppConditionBuilderLabels, type AppConditionBuilderAddProps } from "../../../design-system";
import { useRegistryLocale } from "../../../lib/i18n/locale-context";
import { promotionCustomerMessagesFor } from "../../../lib/i18n/promotion-customer-messages.ts";
import { CampaignCustomerApiError, campaignCustomerTreePath, type CampaignCustomerTreeScope } from "../api/campaign-customer-selection-api.ts";
import type { CampaignCustomerSide } from "../api/campaign-customer-tree-api.ts";
import { CampaignCustomerMultiSelect } from "./campaign-customer-multi-select.tsx";
import { customerTreeSide, replaceCustomerTreeSide, type CustomerCriterion } from "./campaign-customer-tree-model.ts";
import { useCampaignCustomerTree } from "./use-campaign-customer-tree.ts";
import { CampaignAudienceReferencePicker, useCampaignAudienceLabels } from "./campaign-audience-reference-picker.tsx";
import type { CampaignAudienceKind } from "../api/campaign-audience-reference-api.ts";
import type { AppConditionTreeNode } from "../../../design-system/app-condition-builder/condition-types.ts";

export type CampaignCustomerTreeEditorProps = {
  scope: CampaignCustomerTreeScope;
  authorityKey: string;
  request: (path: string, init: RequestInit) => Promise<Response>;
  readOnly?: boolean;
  onExit?: () => void;
};

/** Real persisted customer authoring, never accepts the local preview campaign model. */
export function CampaignCustomerTreeEditor(props: CampaignCustomerTreeEditorProps) {
  return <ScopedCustomerTreeEditor key={JSON.stringify([props.authorityKey, campaignCustomerTreePath(props.scope)])} {...props} />;
}

function ScopedCustomerTreeEditor({ scope, authorityKey, request, readOnly = false, onExit }: CampaignCustomerTreeEditorProps) {
  const { locale } = useRegistryLocale();
  const copy = promotionCustomerMessagesFor(locale.culture);
  const format = new Intl.NumberFormat(locale.culture);
  const tabId = useId();
  const [side, setSide] = useState<CampaignCustomerSide>("include");
  const scopePath = campaignCustomerTreePath(scope);
  // Parent renders may allocate equivalent scope objects; do not discard a dirty tree on identity-equivalent renders.
  const stableScope = useMemo(() => scope, [scopePath]);
  const state = useCampaignCustomerTree(stableScope, request);
  const { draft, snapshot, dirty, busy, error, notice } = state;
  const referenceLabels = useCampaignAudienceLabels(stableScope, request, draft?.nodes, locale.languageId);
  const disabled = readOnly || busy || error !== null;
  const labels: AppConditionBuilderLabels = {
    all: copy.allOfThese, allShort: copy.all, any: copy.anyOfThese, anyShort: copy.any,
    not: copy.invertedResult, notToggle: copy.invertResult, condition: copy.criterion,
    addGroup: copy.addSet, removeGroup: copy.removeSet, removeCondition: copy.removeCriterion,
    emptyGroupTitle: copy.noCriteriaAddedYet, emptyGroupHint: copy.chooseACriterionToAdd,
    connectorAll: copy.and, connectorAny: copy.or, limitReached: copy.theConditionCountOrNesting,
    itemCount: count => format.format(count) + copy.items, combinationLabel: copy.combinationLabel,
  };
  const criterionLabel = (criterion: CustomerCriterion) => criterion.kind === "direct_customer"
    ? copy.directCustomerSelection : (criterion.kind === "membership_level" ? copy.membershipLevel : copy.customerGroups)
      + (referenceLabels.get(criterion.id)?.label ? " — " + referenceLabels.get(criterion.id)!.label : "");
  const excludedCriteria = draft?.nodes.filter(n => n.side === "exclude" && n.kind !== "group") ?? [];
  const excludedCount = excludedCriteria.reduce((sum, node) => sum + (snapshot?.committed.get(node.id)?.memberCount ?? 0), 0);
  const activeTab = side === "exclude" ? "exclude" : draft?.mode ?? "all";
  const selectTab = (tab: "all" | "selected" | "exclude") => {
    if (busy) return;
    if (tab === "exclude") { setSide("exclude"); return; }
    if (!draft || (disabled && draft.mode !== tab)) return;
    setSide("include");
    if (draft.mode !== tab) state.edit({ ...draft, mode: tab });
  };
  const onTabKey = (event: KeyboardEvent<HTMLButtonElement>) => {
    const tabs = (disabled ? [draft?.mode ?? "all", "exclude"] : ["all", "selected", "exclude"]) as ("all" | "selected" | "exclude")[];
    const index = tabs.indexOf(activeTab);
    let next: number;
    if (event.key === "Home") next = 0;
    else if (event.key === "End") next = tabs.length - 1;
    else if (event.key === "ArrowRight" || event.key === "ArrowLeft") {
      const step = (event.key === "ArrowRight" ? 1 : -1) * (locale.direction === "rtl" ? -1 : 1);
      next = (index + step + tabs.length) % tabs.length;
    } else return;
    event.preventDefault();
    selectTab(tabs[next]);
    document.getElementById(tabId + "-" + tabs[next])?.focus();
  };
  const reload = () => {
    if (dirty && !window.confirm(copy.customerTreeReloadConfirm)) return;
    void state.reload();
  };

  return <section className="min-w-0 space-y-4 rounded-ds border border-border bg-surface p-4" dir={locale.direction} lang={locale.culture}
    data-testid="s08-customer-tree-editor">
    <header className="flex flex-wrap items-center justify-between gap-2">
      <h1 className="text-lg font-semibold">{copy.customerTargetTitle}</h1>
      <div className="flex flex-wrap gap-2">
        {onExit && <Button type="button" tone="ghost" disabled={busy} onClick={() => {
          if (!dirty || window.confirm(copy.commercialCampaignLeave)) onExit();
        }} data-testid="s08-exit">{copy.goBack}</Button>}
        <Button type="button" tone="secondary" disabled={busy} onClick={reload} data-testid="s08-reload">{copy.reloadCustomerTree}</Button>
        {!readOnly && <Button type="button" disabled={disabled || !dirty || !draft} onClick={() => void state.save()} data-testid="s08-save">{copy.saveCustomerTree}</Button>}
      </div>
    </header>
    <p className="text-sm text-muted">{copy.manageIncludedAndExcludedCustomers}</p>
    {busy && <p role="status">{copy.preparingSelection}</p>}
    {error !== null && <p role="alert" className="text-sm text-danger">{error instanceof CampaignCustomerApiError && [401,403,404].includes(error.status)
      ? copy.selectionDenied : copy.customerTreeConflict}</p>}
    {notice === "blocked" && <p role="alert" className="text-sm text-warning">{copy.customerTreeRemovalBlocked}</p>}
    {notice === "saved" && <p role="status" className="text-sm text-success">{copy.customerTreeSaved}</p>}
    {draft && snapshot && <>
      {dirty && <p role="status" className="text-sm text-warning">{snapshot.definition ? copy.customerTreePending : copy.customerTreeNotSaved}</p>}
      <div className="grid min-w-0 grid-cols-3 gap-1 sm:gap-2" role="tablist" aria-orientation="horizontal" aria-label={copy.customerTargeting}>
        {(["all", "selected", "exclude"] as const).map(tab => <Button type="button" key={tab} role="tab"
          id={tabId + "-" + tab} aria-controls={tabId + "-panel"} aria-selected={activeTab === tab}
          tabIndex={activeTab === tab ? 0 : -1}
          tone={tab === "exclude" && (activeTab === tab || excludedCriteria.length > 0) ? "warning" : activeTab === tab ? "primary" : "secondary"}
          className="min-h-11 min-w-0 w-full gap-1 whitespace-normal px-1 text-xs leading-5 sm:gap-2 sm:px-3 sm:text-sm"
          disabled={busy || (disabled && tab !== "exclude" && draft.mode !== tab)}
          data-testid={tab === "exclude" ? "s08-excluded" : "s08-mode-" + tab}
          onClick={() => selectTab(tab)} onKeyDown={onTabKey}>
          {tab === "all" ? copy.allCustomers : tab === "selected" ? copy.dynamicSelection : <>
            <span className="min-w-0">{copy.excludedCustomers}</span>
            <span data-testid="s08-excluded-count" className="shrink-0 rounded-full bg-surface px-2 py-0.5 text-xs tabular-nums text-warning">{format.format(excludedCount)}</span>
          </>}
        </Button>)}
      </div>
      <div role="tabpanel" id={tabId + "-panel"} aria-labelledby={tabId + "-" + activeTab} className="min-w-0 space-y-3">
      {side === "include" && draft.mode === "all"
        ? <p className="rounded-ds bg-secondary/30 p-3 text-sm">{copy.allCustomersInTheCampaign}</p>
        : <>
          <p className="text-sm text-muted">{side === "exclude" ? copy.anyoneMatchingAnExclusionIs : copy.defineADynamicAudience}</p>
          <AppConditionBuilder<CustomerCriterion>
            key={side} value={customerTreeSide(draft, side)}
            onChange={next => state.edit(replaceCustomerTreeSide(draft, side, next))}
            locale={locale.language === "fa" ? "fa" : "en"} direction={locale.direction}
            testId={"s08-tree-" + side} labels={labels} disabled={disabled}
            allowGroups={side === "include"} allowNegation={side === "include"} allowOperatorChange={side === "include"}
            maxNodes={256 - draft.nodes.filter(n => n.side !== side).length} createGroupId={() => crypto.randomUUID()}
            renderConditionLabel={criterionLabel}
            renderAddCondition={props => <CustomerCriterionAdder {...props} side={side} scope={stableScope}
              request={request} existingIds={new Set(draft.nodes.map(n => n.id))}
              hasDirect={draft.nodes.some(n => n.side === side && n.kind === "direct_customer")} />}
            renderConditionEditor={({ value, onChange, disabled: blocked }) => {
              const committed = snapshot.committed.get(value.id);
              if (value.kind !== "direct_customer") return <div className="space-y-2">
                {(!referenceLabels.get(value.id)?.active) && <p role="note" className="text-sm text-warning">{copy.customerTreeReferenceUnavailable}</p>}
                <Select aria-label={copy.matchingOperator} value={value.operator} disabled={blocked}
                  onChange={event => onChange({ ...value, operator: event.target.value === "not_in" ? "not_in" : "in" })}>
                  <option value="in">{copy.includesSelectedValues}</option>
                  <option value="not_in">{copy.excludesSelectedValues}</option>
                </Select>
              </div>;
              return <div className="space-y-3">
                <Select aria-label={copy.matchingOperator} value={value.operator} disabled={blocked}
                  onChange={event => onChange({ ...value, operator: event.target.value === "not_in" ? "not_in" : "in" })}>
                  <option value="in">{copy.includesSelectedValues}</option>
                  <option value="not_in">{copy.excludesSelectedValues}</option>
                </Select>
                {committed ? <CampaignCustomerMultiSelect scope={{ ...scope, side, criterionId: value.id }}
                  authorityKey={authorityKey} committed={committed} request={request}
                  disabled={blocked || dirty} onChange={receipt => state.acknowledge(value.id, receipt)}
                  testId={"s08-select-" + value.id} /> : <p className="text-sm text-muted">{copy.customerTreePending}</p>}
              </div>;
            }}
          />
          <p className="text-xs text-muted">{copy.customerTreeCommitNote}</p>
        </>}
      </div>
    </>}
  </section>;
}

function CustomerCriterionAdder({ onAdd, onAddNodes, disabled, remainingNodes, canAddNested, singleChild, side, scope, request, existingIds, hasDirect }: AppConditionBuilderAddProps<CustomerCriterion> & {
  side: CampaignCustomerSide; scope: CampaignCustomerTreeScope; request: CampaignCustomerTreeEditorProps["request"];
  existingIds: ReadonlySet<string>; hasDirect: boolean;
}) {
  const { locale } = useRegistryLocale();
  const copy = promotionCustomerMessagesFor(locale.culture);
  const [kind, setKind] = useState<CampaignAudienceKind | "">("");
  const maximum = Math.max(1, side === "exclude" ? remainingNodes
    : canAddNested && remainingNodes >= 3 ? remainingNodes - 1 : 1);
  const addReferences = (ids: readonly string[]) => {
    if (disabled || !kind || ids.length === 0 || ids.length > maximum || ids.some(id => existingIds.has(id))) return;
    const leaves: AppConditionTreeNode<CustomerCriterion>[] = ids.map(id => ({ kind: "condition", id,
      value: { id, kind, operator: "in" } }));
    // Multiple levels/groups in one picker mean ANY of those references, not simultaneous membership in every level.
    if (side === "include" && leaves.length > 1) onAddNodes([{ kind: "group", id: crypto.randomUUID(), operator: "any", children: leaves }]);
    else if (!singleChild || leaves.length === 1) onAddNodes(leaves);
    setKind("");
  };
  return <div className="space-y-2">
    <Select aria-label={copy.chooseASelectionType} data-testid={"s08-add-" + side} value={kind} disabled={disabled} onChange={event => {
      const next = event.target.value;
      if (next === "direct_customer" && !hasDirect) {
        const id = crypto.randomUUID();
        onAdd({ kind: "condition", id, value: { id, kind: "direct_customer", operator: "in" } });
        setKind("");
      } else setKind(next === "membership_level" || next === "customer_group" ? next : "");
    }}>
      <option value="">{copy.chooseASelectionType}</option>
      <option value="direct_customer" disabled={hasDirect}>{copy.directCustomerSelection}</option>
      <option value="membership_level">{copy.membershipLevel}</option>
      <option value="customer_group">{copy.customerGroups}</option>
    </Select>
    {kind && <CampaignAudienceReferencePicker key={kind} scope={scope} request={request} kind={kind} existingIds={existingIds}
      maximum={maximum} disabled={disabled} onConfirm={addReferences} onClose={() => setKind("")} />}
  </div>;
}
