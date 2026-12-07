"use client";

import { useState } from "react";
import { AppConditionBuilder, Button, Select, type AppConditionBuilderLabels } from "../../../design-system";
import { useRegistryLocale } from "../../../lib/i18n/locale-context";
import { promotionCustomerMessagesFor } from "../../../lib/i18n/promotion-customer-messages.ts";
import { CampaignCustomerApiError, campaignCustomerTreePath, type CampaignCustomerTreeScope } from "../api/campaign-customer-selection-api.ts";
import type { CampaignCustomerSide } from "../api/campaign-customer-tree-api.ts";
import { CampaignCustomerMultiSelect } from "./campaign-customer-multi-select.tsx";
import { customerTreeSide, replaceCustomerTreeSide, type CustomerCriterion } from "./campaign-customer-tree-model.ts";
import { useCampaignCustomerTree } from "./use-campaign-customer-tree.ts";

export type CampaignCustomerTreeEditorProps = {
  scope: CampaignCustomerTreeScope;
  authorityKey: string;
  request: (path: string, init: RequestInit) => Promise<Response>;
  readOnly?: boolean;
};

/** Real persisted customer authoring, never accepts the local preview campaign model. */
export function CampaignCustomerTreeEditor(props: CampaignCustomerTreeEditorProps) {
  return <ScopedCustomerTreeEditor key={JSON.stringify([props.authorityKey, campaignCustomerTreePath(props.scope)])} {...props} />;
}

function ScopedCustomerTreeEditor({ scope, authorityKey, request, readOnly = false }: CampaignCustomerTreeEditorProps) {
  const { locale } = useRegistryLocale();
  const copy = promotionCustomerMessagesFor(locale.culture);
  const format = new Intl.NumberFormat(locale.culture);
  const [side, setSide] = useState<CampaignCustomerSide>("include");
  const state = useCampaignCustomerTree(scope, request);
  const { draft, snapshot, dirty, busy, error, notice } = state;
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
    ? copy.directCustomerSelection : criterion.kind === "membership_level" ? copy.membershipLevel : copy.customerGroups;
  const excludedCriteria = draft?.nodes.filter(n => n.side === "exclude" && n.kind !== "group").length ?? 0;
  const reload = () => {
    if (dirty && !window.confirm(copy.customerTreeReloadConfirm)) return;
    void state.reload();
  };

  return <section className="min-w-0 space-y-4 rounded-ds border border-border bg-surface p-4" dir={locale.direction} lang={locale.culture}
    data-testid="s08-customer-tree-editor">
    <header className="flex flex-wrap items-center justify-between gap-2">
      <h1 className="text-lg font-semibold">{copy.customerTargetTitle}</h1>
      <div className="flex flex-wrap gap-2">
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
      <div className="flex flex-wrap gap-2" role="group" aria-label={copy.customerTargeting}>
        {(["all", "selected"] as const).map(mode => <Button type="button" key={mode}
          tone={side === "include" && draft.mode === mode ? "primary" : "secondary"}
          aria-pressed={side === "include" && draft.mode === mode} disabled={busy}
          data-testid={"s08-mode-" + mode} onClick={() => {
            setSide("include");
            if (!disabled && draft.mode !== mode) state.edit({ ...draft, mode });
          }}>{mode === "all" ? copy.allCustomers : copy.dynamicSelection}</Button>)}
        <Button type="button" tone={side === "exclude" ? "primary" : "secondary"} aria-pressed={side === "exclude"}
          className={excludedCriteria > 0 && side !== "exclude" ? "text-warning border-warning" : undefined}
          disabled={busy} data-testid="s08-excluded" onClick={() => setSide("exclude")}>
          {copy.excludedCustomers} ({format.format(excludedCriteria)})
        </Button>
      </div>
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
            renderAddCondition={({ disabled: blocked, onAdd }) => <Select aria-label={copy.chooseASelectionType}
              value="" disabled={blocked} onChange={event => {
                if (event.target.value !== "direct_customer") return;
                const id = crypto.randomUUID();
                onAdd({ kind: "condition", id, value: { id, kind: "direct_customer", operator: "in" } });
              }}>
              <option value="">{copy.chooseASelectionType}</option>
              <option value="direct_customer">{copy.directCustomerSelection}</option>
              <option value="membership_level" disabled>{copy.membershipLevel}</option>
              <option value="customer_group" disabled>{copy.customerGroups}</option>
            </Select>}
            renderConditionEditor={({ value, onChange, disabled: blocked }) => {
              const committed = snapshot.committed.get(value.id);
              if (value.kind !== "direct_customer") return <p role="note" className="text-sm text-warning">{copy.customerTreeReferenceUnavailable}</p>;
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
    </>}
  </section>;
}
