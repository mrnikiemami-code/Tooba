"use client";

import { useEffect, useMemo, useRef, useState } from "react";
import { Button, Field, Input, Select } from "../../../design-system";
import { useRegistryLocale } from "../../../lib/i18n/locale-context";
import { contractOptionLabel, partnerReferenceMessagesFor, type PartnerReferenceMessages } from "../../../lib/i18n/partner-reference-messages.ts";
import { CampaignCustomerApiError, type CampaignCustomerOwner } from "../api/campaign-customer-selection-api.ts";
import {
  createCampaignConditionApi, type CampaignConditionFact, type CampaignConditionNode,
  type CampaignConditionRule, type CampaignSelectionEditSession,
} from "../api/campaign-condition-api.ts";
import {
  loadPromotionReferencePage, type PromotionPagedReferenceKind, type PromotionReferenceRow,
} from "../api/condition-reference-api.ts";

export type CampaignConditionEditorProps = {
  owner: CampaignCustomerOwner;
  campaignId: string;
  campaignRevision: number;
  request: (path: string, init: RequestInit) => Promise<Response>;
  onCampaignChanged: () => void;
  onExit: () => void;
};

const conditionFacts: readonly CampaignConditionFact[] = [
  "seller_party_id", "brand_id", "category_id", "product_id", "variant_id", "offer_id",
];
const operatorsFor = (fact: CampaignConditionFact): readonly string[] =>
  fact === "offer_id" ? ["in", "not_in", "all_of"] : ["eq", "neq", "in", "not_in"];
const referenceKindFor = (fact: string | null): PromotionPagedReferenceKind => {
  switch (fact) {
    case "seller_party_id": return "seller";
    case "brand_id": return "brand";
    case "category_id": return "category";
    case "product_id": return "product";
    case "variant_id": return "variant";
    default: return "offer";
  }
};
const guidPattern = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;
const conditionErrorText = (error: unknown, copy: PartnerReferenceMessages): string => {
  if (error instanceof CampaignCustomerApiError) {
    if (error.status === 401 || error.status === 403) return copy.contractDenied;
    if (error.code === "promotion.authoring.revision_conflict") return copy.contractConflict;
  }
  return copy.conditionError;
};

/** Operational S11 condition scope editor; membership and target facts stay server-owned. */
export function CampaignConditionEditor(props: CampaignConditionEditorProps) {
  const { locale } = useRegistryLocale();
  const copy = partnerReferenceMessagesFor(locale.culture);
  const optionLabel = (token: string | null) => contractOptionLabel(locale.culture, token);
  const ownerKey = JSON.stringify(props.owner);
  const api = useMemo(() => createCampaignConditionApi(props.owner, props.request), [ownerKey, props.request]);
  const [rules, setRules] = useState<CampaignConditionRule[] | null>(null);
  const [selectedPromotionId, setSelectedPromotionId] = useState<string>("");
  const [ruleName, setRuleName] = useState("");
  const [nodes, setNodes] = useState<CampaignConditionNode[]>([]);
  const [nodesTotal, setNodesTotal] = useState(0);
  const [nodePage, setNodePage] = useState(1);
  const [versionRevision, setVersionRevision] = useState<number | null>(null);
  const [appendFact, setAppendFact] = useState<CampaignConditionFact>("seller_party_id");
  const [appendOperator, setAppendOperator] = useState("in");
  const [includeDescendants, setIncludeDescendants] = useState(false);
  const [editing, setEditing] = useState<CampaignConditionNode | null>(null);
  const [session, setSession] = useState<CampaignSelectionEditSession | null>(null);
  const [memberRevision, setMemberRevision] = useState<number>(0);
  const [members, setMembers] = useState<string[]>([]);
  const [memberTotal, setMemberTotal] = useState(0);
  const [nextCursor, setNextCursor] = useState<string | null>(null);
  const [pendingAdd, setPendingAdd] = useState<string[]>([]);
  const [pendingRemove, setPendingRemove] = useState<string[]>([]);
  const [refSearch, setRefSearch] = useState("");
  const [refPage, setRefPage] = useState(1);
  const [refRows, setRefRows] = useState<PromotionReferenceRow[]>([]);
  const [refTotal, setRefTotal] = useState(0);
  const [offerIdsText, setOfferIdsText] = useState("");
  const [busy, setBusy] = useState(true);
  const [error, setError] = useState<unknown>(null);
  const [notice, setNotice] = useState<string | null>(null);
  const locked = useRef(false);

  const run = async (action: () => Promise<void>) => {
    if (locked.current) return;
    locked.current = true;
    setBusy(true);
    setError(null);
    try { await action(); }
    catch (failure) { setError(failure); }
    finally { locked.current = false; setBusy(false); }
  };

  const selectedRule = rules?.find(rule => rule.promotionId === selectedPromotionId) ?? null;

  const loadChildren = async (rule: CampaignConditionRule, page: number) => {
    const result = await api.readChildren(rule.promotionId, rule.versionId, rule.rootNodeId, page);
    setNodes(current => page === 1 ? result.rows : [...current, ...result.rows]);
    setNodesTotal(result.totalCount);
    setNodePage(page);
    setVersionRevision(result.revision);
  };

  useEffect(() => {
    let cancelled = false;
    void run(async () => {
      const page = await api.readRules(props.campaignId, 1);
      if (cancelled) return;
      setRules(page.rows);
      if (page.rows.length > 0) {
        const first = page.rows[0]!;
        setSelectedPromotionId(current => current && page.rows.some(rule => rule.promotionId === current) ? current : first.promotionId);
      } else {
        setSelectedPromotionId("");
        setNodes([]);
        setNodesTotal(0);
        setVersionRevision(null);
      }
    });
    return () => { cancelled = true; };
  }, [api, props.campaignId]);

  useEffect(() => {
    if (!selectedRule) return;
    let cancelled = false;
    void run(async () => {
      const result = await api.readChildren(selectedRule.promotionId, selectedRule.versionId, selectedRule.rootNodeId, 1);
      if (cancelled) return;
      setNodes(result.rows);
      setNodesTotal(result.totalCount);
      setNodePage(1);
      setVersionRevision(result.revision);
    });
    return () => { cancelled = true; };
  }, [api, selectedRule?.promotionId, selectedRule?.versionId, selectedRule?.rootNodeId]);

  const createRule = () => {
    if (!ruleName.trim() || busy) return;
    void run(async () => {
      const receipt = await api.appendRule(props.campaignId, ruleName, props.campaignRevision);
      setRules([receipt.rule]);
      setSelectedPromotionId(receipt.rule.promotionId);
      setRuleName("");
      setNotice(copy.conditionRuleTitle + ": " + receipt.rule.name);
      props.onCampaignChanged();
    });
  };

  const appendNode = () => {
    if (!selectedRule || busy) return;
    const operators = operatorsFor(appendFact);
    const operator = operators.includes(appendOperator) ? appendOperator : operators[0]!;
    void run(async () => {
      const receipt = await api.appendNode(selectedRule.promotionId, {
        versionId: selectedRule.versionId,
        parentId: selectedRule.rootNodeId,
        expectedRevision: versionRevision ?? selectedRule.revision,
        node: {
          groupOperator: null, targetFact: appendFact, comparisonOperator: operator,
          includeDescendants: appendFact === "category_id" ? includeDescendants : false,
          scalar: null, referenceSet: null, qualifyingQuantity: null,
        },
      });
      setVersionRevision(receipt.revision);
      await loadChildren(selectedRule, 1);
    });
  };

  const loadMembers = async (activeSession: CampaignSelectionEditSession, cursor: string | null, append: boolean) => {
    if (!selectedRule) return;
    const page = await api.readSessionMembers(selectedRule.promotionId, activeSession.sessionId, cursor);
    setMembers(current => append ? [...current, ...page.referenceIds] : page.referenceIds);
    setMemberTotal(page.totalCount);
    setMemberRevision(page.sessionRevision);
    setNextCursor(page.nextCursor);
  };

  const beginEdit = (node: CampaignConditionNode) => {
    const selectionSetId = node.selectionSetId;
    if (!selectedRule || !selectionSetId || busy) return;
    void run(async () => {
      const created = await api.beginSelectionEdit(selectedRule.promotionId, selectionSetId, {
        versionId: selectedRule.versionId,
        expectedVersionRevision: versionRevision ?? selectedRule.revision,
        expectedSetRevision: node.selectionSetRevision ?? 0,
      });
      setEditing(node);
      setSession(created);
      setMembers([]);
      setMemberTotal(0);
      setNextCursor(null);
      setPendingAdd([]);
      setPendingRemove([]);
      setRefSearch("");
      setRefPage(1);
      setRefRows([]);
      setRefTotal(0);
      setOfferIdsText("");
      setNotice(null);
      await loadMembers(created, null, false);
    });
  };

  const closeSession = () => {
    setEditing(null);
    setSession(null);
    setMembers([]);
    setPendingAdd([]);
    setPendingRemove([]);
    setRefRows([]);
  };

  const resolveApplicableAdd = () => pendingAdd.filter(id => !members.includes(id) && !pendingRemove.includes(id));
  const resolveApplicableRemove = () => pendingRemove.filter(id => members.includes(id));

  const applyDelta = () => {
    if (!selectedRule || !session || busy) return;
    const add = resolveApplicableAdd();
    const remove = resolveApplicableRemove();
    if (add.length + remove.length === 0 || add.length + remove.length > 200) return;
    void run(async () => {
      const updated = await api.applySelectionDelta(selectedRule.promotionId, session.sessionId, {
        expectedSessionRevision: memberRevision || session.revision,
        locale: locale.culture, add, remove,
      });
      setSession(updated);
      setPendingAdd([]);
      setPendingRemove([]);
      await loadMembers(updated, null, false);
    });
  };

  const confirmSession = () => {
    if (!selectedRule || !session || busy) return;
    const pendingCount = resolveApplicableAdd().length + resolveApplicableRemove().length;
    if (pendingCount > 0) return;
    void run(async () => {
      const receipt = await api.confirmSelection(selectedRule.promotionId, session.sessionId, memberRevision || session.revision);
      setVersionRevision(receipt.versionRevision);
      closeSession();
      setNotice(copy.conditionMemberTotals + ": " + receipt.totalCount);
      await loadChildren(selectedRule, 1);
    });
  };

  const cancelSession = () => {
    if (!selectedRule || !session || busy) return;
    void run(async () => {
      await api.cancelSelection(selectedRule.promotionId, session.sessionId, memberRevision || session.revision);
      closeSession();
    });
  };

  const referenceKind = referenceKindFor(editing?.predicateFact ?? null);

  const searchReferences = (page: number) => {
    if (referenceKind === "offer" || busy) return;
    void run(async () => {
      const result = await loadPromotionReferencePage(referenceKind, refSearch, page);
      setRefRows(current => page === 1 ? result.rows : [...current, ...result.rows]);
      setRefTotal(result.total);
      setRefPage(page);
    });
  };

  const verifyOfferIds = () => {
    if (busy) return;
    const ids = offerIdsText.split(/[\s,]+/).map(value => value.trim()).filter(value => guidPattern.test(value));
    const unique = [...new Set(ids.map(id => id.toLowerCase()))].slice(0, 20);
    if (unique.length === 0 || unique.some(id => id === "00000000-0000-0000-0000-000000000000")) return;
    void run(async () => {
      const result = await loadPromotionReferencePage("offer", "", 1, unique);
      setRefRows(result.rows);
      setRefTotal(result.total);
      setRefPage(1);
    });
  };

  const toggleAdd = (id: string) => setPendingAdd(current => {
    const key = id.toLowerCase();
    return current.includes(key) ? current.filter(item => item !== key) : [...current, key];
  });
  const toggleRemove = (id: string) => setPendingRemove(current => {
    const key = id.toLowerCase();
    return current.includes(key) ? current.filter(item => item !== key) : [...current, key];
  });

  const errorBlock = error === null ? null : <div role="alert" className="space-y-2 rounded-ds border border-border p-3 text-sm text-danger">
    <p>{conditionErrorText(error, copy)}</p>
  </div>;

  return <div className="min-w-0 space-y-4 rounded-ds border border-border bg-surface p-3" data-testid="campaign-condition-editor">
    <header className="flex flex-wrap items-center justify-between gap-2">
      <h2 className="font-medium">{copy.conditionRuleTitle}</h2>
      <Button type="button" tone="secondary" disabled={busy} onClick={props.onExit}>{copy.contractDocumentTab}</Button>
    </header>
    {notice && <p role="status" className="text-sm text-muted">{notice}</p>}
    {errorBlock}
    {rules === null && busy && <p role="status">{copy.contractLoading}</p>}
    {rules !== null && rules.length === 0 && <div className="flex flex-wrap items-end gap-2">
      <Field id="condition-rule-name" label={copy.conditionRuleName}>
        <Input value={ruleName} maxLength={256} disabled={busy} onChange={event => setRuleName(event.target.value)} />
      </Field>
      <Button type="button" disabled={busy || !ruleName.trim()} onClick={createRule} data-testid="condition-rule-create">
        {copy.conditionRuleAppend}
      </Button>
    </div>}
    {rules !== null && rules.length > 0 && selectedRule && <section className="space-y-3">
      {rules.length > 1 && <Field id="condition-rule-select" label={copy.conditionRuleSelect}>
        <Select value={selectedPromotionId} disabled={busy} onChange={event => setSelectedPromotionId(event.target.value)}>
          {rules.map(rule => <option key={rule.promotionId} value={rule.promotionId}>{rule.name}</option>)}
        </Select>
      </Field>}
      <p className="text-sm text-muted">
        {selectedRule.name} — {copy.conditionRuleRevision}: {versionRevision ?? selectedRule.revision}
      </p>
      <h3 className="font-medium">{copy.conditionRootTitle}</h3>
      {nodes.length === 0 && <p className="text-xs text-muted">{copy.conditionNodeEmpty}</p>}
      <ul className="space-y-2">
        {nodes.map(node => <li key={node.nodeId} className="flex flex-wrap items-center justify-between gap-2 rounded-ds border border-border p-2">
          <span className="min-w-0 break-words text-sm">
            {node.nodeKind === "group"
              ? optionLabel(node.groupOperator)
              : <>{optionLabel(node.predicateFact)} — {optionLabel(node.comparisonOperator)}{node.includeDescendants ? " (" + copy.conditionNodeIncludeDescendants + ")" : ""}</>}
            {" — "}{copy.conditionNodeMembers}: {node.memberCount}
          </span>
          {node.selectionSetId && <Button type="button" tone="secondary" disabled={busy}
            onClick={() => beginEdit(node)} data-testid={"condition-node-edit-" + node.nodeId}>
            {copy.conditionNodeEditMembers}
          </Button>}
        </li>)}
      </ul>
      {nodesTotal > nodes.length && <Button type="button" tone="secondary" disabled={busy}
        onClick={() => void run(async () => { if (selectedRule) await loadChildren(selectedRule, nodePage + 1); })}>
        {copy.conditionMemberLoadMore}
      </Button>}
      <div className="grid gap-2 rounded-ds border border-border p-2 sm:grid-cols-[1fr_1fr_auto_auto]">
        <Field id="condition-node-fact" label={copy.conditionNodeFact}>
          <Select value={appendFact} disabled={busy} onChange={event => {
            const fact = event.target.value as CampaignConditionFact;
            setAppendFact(fact);
            setAppendOperator(operatorsFor(fact)[0]!);
            if (fact !== "category_id") setIncludeDescendants(false);
          }}>
            {conditionFacts.map(fact => <option key={fact} value={fact}>{optionLabel(fact)}</option>)}
          </Select>
        </Field>
        <Field id="condition-node-operator" label={copy.conditionNodeOperator}>
          <Select value={appendOperator} disabled={busy} onChange={event => setAppendOperator(event.target.value)}>
            {operatorsFor(appendFact).map(op => <option key={op} value={op}>{optionLabel(op)}</option>)}
          </Select>
        </Field>
        <label className="flex items-end gap-2 pb-2 text-sm">
          <input type="checkbox" disabled={busy || appendFact !== "category_id"} checked={includeDescendants}
            onChange={event => setIncludeDescendants(event.target.checked)} />
          {copy.conditionNodeIncludeDescendants}
        </label>
        <div className="flex items-end">
          <Button type="button" tone="secondary" disabled={busy} onClick={appendNode} data-testid="condition-node-append">
            {copy.conditionNodeAppend}
          </Button>
        </div>
      </div>
      {editing && session && <section className="space-y-3 rounded-ds border border-border p-3" data-testid="condition-member-editor">
        <h3 className="font-medium">{copy.conditionMemberTitle} — {optionLabel(editing.predicateFact)}</h3>
        <div className="space-y-1">
          <p className="text-xs text-muted">{copy.conditionMemberTotals}: {memberTotal}</p>
          {members.length === 0 && <p className="text-xs text-muted">{copy.conditionMemberEmpty}</p>}
          <ul className="space-y-1">
            {members.map(id => {
              const removing = pendingRemove.includes(id.toLowerCase());
              return <li key={id} className="flex items-center justify-between gap-2 text-xs" dir="ltr">
                <span className="break-all font-mono">{id}</span>
                <Button type="button" tone="secondary" disabled={busy} onClick={() => toggleRemove(id)}>
                  {removing ? copy.conditionMemberCancel : copy.conditionMemberRemove}
                </Button>
              </li>;
            })}
          </ul>
          {nextCursor && <Button type="button" tone="secondary" disabled={busy}
            onClick={() => void run(async () => { if (session) await loadMembers(session, nextCursor, true); })}>
            {copy.conditionMemberLoadMore}
          </Button>}
        </div>
        {referenceKind === "offer"
          ? <div className="space-y-2">
            <Field id="condition-offer-ids" label={copy.conditionMemberOfferIds}>
              <Input value={offerIdsText} dir="ltr" disabled={busy} onChange={event => setOfferIdsText(event.target.value)} />
            </Field>
            <Button type="button" tone="secondary" disabled={busy} onClick={verifyOfferIds}>{copy.conditionMemberOfferVerify}</Button>
          </div>
          : <div className="flex flex-wrap items-end gap-2">
            <Field id="condition-member-search" label={copy.conditionMemberSearch}>
              <Input value={refSearch} maxLength={200} disabled={busy} onChange={event => setRefSearch(event.target.value)} />
            </Field>
            <Button type="button" tone="secondary" disabled={busy} onClick={() => searchReferences(1)}>
              {copy.conditionMemberSearch}
            </Button>
          </div>}
        <ul className="space-y-1">
          {refRows.map(row => {
            const key = row.id.toLowerCase();
            const member = members.includes(key);
            const adding = pendingAdd.includes(key) && !member;
            return <li key={row.id} className="flex items-center justify-between gap-2 rounded-ds border border-border p-1 text-xs">
              <span className="min-w-0 break-words">{row.label || row.id}</span>
              <Button type="button" tone="secondary" disabled={busy || (member && !pendingRemove.includes(key))}
                onClick={() => toggleAdd(key)}>
                {adding ? copy.conditionMemberCancel : copy.conditionMemberAdd}
              </Button>
            </li>;
          })}
        </ul>
        {referenceKind !== "offer" && refTotal > refRows.length && <Button type="button" tone="secondary" disabled={busy}
          onClick={() => searchReferences(refPage + 1)}>{copy.conditionMemberLoadMore}</Button>}
        <div className="flex flex-wrap items-center justify-between gap-2">
          <p className="text-xs text-muted">
            {copy.conditionMemberSelected}: {resolveApplicableAdd().length} — {copy.conditionMemberRemoved}: {resolveApplicableRemove().length}
          </p>
          <div className="flex flex-wrap gap-2">
            <Button type="button" tone="secondary" disabled={busy || resolveApplicableAdd().length + resolveApplicableRemove().length === 0}
              onClick={applyDelta} data-testid="condition-member-apply">{copy.conditionMemberAdd}</Button>
            <Button type="button" disabled={busy || resolveApplicableAdd().length + resolveApplicableRemove().length > 0}
              onClick={confirmSession} data-testid="condition-member-confirm">{copy.conditionMemberConfirm}</Button>
            <Button type="button" tone="secondary" disabled={busy} onClick={cancelSession}>{copy.conditionMemberCancel}</Button>
          </div>
        </div>
      </section>}
    </section>}
  </div>;
}
