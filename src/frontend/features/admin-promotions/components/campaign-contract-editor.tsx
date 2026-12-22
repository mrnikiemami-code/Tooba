"use client";

import { useEffect, useMemo, useRef, useState } from "react";
import { Button, Field, Input, MoneyInput, Select } from "../../../design-system";
import { useRegistryLocale } from "../../../lib/i18n/locale-context";
import { contractBlockerLabel, contractOptionLabel, partnerReferenceMessagesFor, type PartnerReferenceMessages } from "../../../lib/i18n/partner-reference-messages.ts";
import { CampaignCustomerApiError, type CampaignCustomerOwner, type CampaignCustomerTreeScope } from "../api/campaign-customer-selection-api.ts";
import {
  createCampaignContractApi, type CampaignContractBenefitInput, type CampaignContractDocument,
  type CampaignContractFundingAllocationInput, type CampaignContractFundingPlanInput,
  type CampaignContractFunderLimitInput, type CampaignContractLifecycle, type CampaignContractLimitsInput,
  type CampaignContractSnapshot,
} from "../api/campaign-contract-api.ts";
import { commercialCampaignCollectionPath } from "../api/commercial-campaign-api.ts";
import {
  contractBudgetModes, contractClaimPolicies, contractFixedModes, contractFunderKinds, contractPartyTypes,
  contractPeriods, contractPlanModes, createContractDraftFromSnapshot, defaultContractAllocations,
  isEditableSingleBenefit, newContractBenefit, nextCampaignContractStatuses, normalizeContractDocumentForSave,
  validateContractDraftInput, type ContractDraft,
} from "../api/contract-draft.ts";
import { CampaignCustomerTreeEditor } from "./campaign-customer-tree-editor.tsx";
import { CommercialCampaignDateTime } from "./commercial-campaign-date-time.tsx";
import { PartnerSearchSelect } from "./partner-search-select.tsx";

export type CampaignContractEditorProps = {
  owner: CampaignCustomerOwner;
  campaignId: string;
  authorityKey: string;
  request: (path: string, init: RequestInit) => Promise<Response>;
  onExit?: () => void;
};

const statusKey: Record<CampaignContractLifecycle, keyof PartnerReferenceMessages> = {
  draft: "statusDraft", confirmed: "statusConfirmed", published: "statusPublished",
  active: "statusActive", expired: "statusExpired", withdrawn: "statusWithdrawn",
  superseded: "statusSuperseded",
};
const nextKey: Partial<Record<CampaignContractLifecycle, keyof PartnerReferenceMessages>> = {
  confirmed: "nextConfirm", published: "nextPublish", active: "nextActivate",
  expired: "nextExpire", withdrawn: "nextWithdraw", superseded: "nextSupersede",
};
const transitionText = (copy: PartnerReferenceMessages, next: CampaignContractLifecycle): string => {
  const key = nextKey[next];
  return copy.contractTransitionAction.replace("{status}", key ? copy[key] : next);
};
const parseNullableInt = (raw: string): number | null => raw.trim() === "" ? null : Number(raw);

function contractErrorText(error: unknown, copy: PartnerReferenceMessages): string {
  if (error instanceof CampaignCustomerApiError) {
    if (error.status === 401 || error.status === 403) return copy.contractDenied;
    if (error.code === "promotion.authoring.revision_conflict") return copy.contractConflict;
    if (error.status >= 400 && error.status < 500) return copy.contractValidationError;
  }
  return copy.contractUnavailable;
}

/** Operational S11 contract authoring; the Host validates, resolves partner/supplier facts and owns gates. */
export function CampaignContractEditor(props: CampaignContractEditorProps) {
  return <ScopedContractEditor
    key={JSON.stringify([props.authorityKey, props.campaignId, commercialCampaignCollectionPath(props.owner)])}
    {...props} />;
}

function ScopedContractEditor({ owner, campaignId, authorityKey, request, onExit }: CampaignContractEditorProps) {
  const { locale } = useRegistryLocale();
  const copy = partnerReferenceMessagesFor(locale.culture);
  const optionLabel = (token: string | null) => contractOptionLabel(locale.culture, token);
  const blockerLabel = (code: string) => contractBlockerLabel(locale.culture, code);
  const ownerKey = commercialCampaignCollectionPath(owner);
  const api = useMemo(() => createCampaignContractApi(owner, request), [ownerKey, request]);
  const [snapshot, setSnapshot] = useState<CampaignContractSnapshot | null>(null);
  const [draft, setDraft] = useState<ContractDraft | null>(null);
  const [tab, setTab] = useState<"document" | "audience">("document");
  const [reason, setReason] = useState("");
  const [overridePick, setOverridePick] = useState("");
  const [newFamily, setNewFamily] = useState<"percentage_off" | "fixed_amount_off">("percentage_off");
  const [busy, setBusy] = useState(true);
  const [error, setError] = useState<unknown>(null);
  const [notice, setNotice] = useState<string | null>(null);
  const locked = useRef(false);
  const generation = useRef(0);
  const baselineDraft = useRef<string | null>(null);
  const dirty = draft !== null && JSON.stringify(draft) !== baselineDraft.current;

  const run = async (action: (active: () => boolean) => Promise<void>) => {
    if (locked.current) return;
    locked.current = true;
    const ticket = ++generation.current;
    const active = () => generation.current === ticket;
    setBusy(true);
    setError(null);
    setNotice(null);
    try { await action(active); }
    catch (failure) { if (active()) setError(failure); }
    finally { if (active()) { locked.current = false; setBusy(false); } }
  };
  const apply = (next: CampaignContractSnapshot) => {
    setSnapshot(next);
    const loaded = createContractDraftFromSnapshot(next);
    baselineDraft.current = JSON.stringify(loaded);
    setDraft(loaded);
    setOverridePick("");
  };
  const load = () => run(async active => {
    const next = await api.read(campaignId);
    if (active()) apply(next);
  });
  useEffect(() => {
    void load();
    return () => { generation.current++; locked.current = false; };
  }, [api, campaignId]);

  const updateDocument = (patch: Partial<CampaignContractDocument>) =>
    setDraft(current => current ? { ...current, document: { ...current.document, ...patch } } : current);
  const updateBenefit = (index: number, patch: Partial<CampaignContractBenefitInput>) =>
    setDraft(current => current ? {
      ...current,
      document: {
        ...current.document,
        benefits: current.document.benefits.map((benefit, i) => i === index ? { ...benefit, ...patch } : benefit),
      },
    } : current);
  const addBenefit = (family: "percentage_off" | "fixed_amount_off") =>
    setDraft(current => current ? {
      ...current,
      document: { ...current.document, benefits: [...current.document.benefits, newContractBenefit(family)] },
    } : current);
  const removeBenefit = (benefitId: string) =>
    setDraft(current => current ? {
      ...current,
      document: {
        ...current.document,
        benefits: current.document.benefits.filter(benefit => benefit.benefitId !== benefitId),
        fundingPlans: current.document.fundingPlans.filter(plan =>
          plan.planScope !== "benefit_override" || plan.benefitId !== benefitId),
      },
    } : current);
  const updatePlan = (planId: string, patch: Partial<CampaignContractFundingPlanInput>) =>
    setDraft(current => current ? {
      ...current,
      document: {
        ...current.document,
        fundingPlans: current.document.fundingPlans.map(plan => plan.planId === planId ? { ...plan, ...patch } : plan),
      },
    } : current);
  const changePlanMode = (planId: string, mode: string) =>
    updatePlan(planId, { mode, allocations: defaultContractAllocations(mode) });
  const addOverridePlan = (benefitId: string) =>
    setDraft(current => current ? {
      ...current,
      document: {
        ...current.document,
        fundingPlans: [...current.document.fundingPlans, {
          planId: crypto.randomUUID(), planScope: "benefit_override", benefitId, mode: "platform",
          allocations: defaultContractAllocations("platform"),
        }],
      },
    } : current);
  const removeOverridePlan = (planId: string) =>
    setDraft(current => current ? {
      ...current,
      document: {
        ...current.document,
        fundingPlans: current.document.fundingPlans.filter(plan => plan.planId !== planId),
      },
    } : current);
  const updateAllocation = (planId: string, allocationId: string, patch: Partial<CampaignContractFundingAllocationInput>) =>
    setDraft(current => current ? {
      ...current,
      document: {
        ...current.document,
        fundingPlans: current.document.fundingPlans.map(plan => plan.planId === planId ? {
          ...plan,
          allocations: plan.allocations.map(allocation =>
            allocation.allocationId === allocationId ? { ...allocation, ...patch } : allocation),
        } : plan),
      },
    } : current);
  const addAllocation = (planId: string) =>
    setDraft(current => current ? {
      ...current,
      document: {
        ...current.document,
        fundingPlans: current.document.fundingPlans.map(plan => plan.planId === planId ? {
          ...plan,
          allocations: [...plan.allocations, {
            allocationId: crypto.randomUUID(), partyType: "partner", partyId: null, shareBps: null,
          }],
        } : plan),
      },
    } : current);
  const removeAllocation = (planId: string, allocationId: string) =>
    setDraft(current => current ? {
      ...current,
      document: {
        ...current.document,
        fundingPlans: current.document.fundingPlans.map(plan => plan.planId === planId ? {
          ...plan,
          allocations: plan.allocations.filter(allocation => allocation.allocationId !== allocationId),
        } : plan),
      },
    } : current);
  const updateLimits = (patch: Partial<CampaignContractLimitsInput>) =>
    setDraft(current => current && current.document.limits ? {
      ...current,
      document: { ...current.document, limits: { ...current.document.limits, ...patch } },
    } : current);
  const addFunderLimit = () =>
    setDraft(current => current && current.document.limits ? {
      ...current,
      document: {
        ...current.document,
        limits: {
          ...current.document.limits,
          funderLimits: [...current.document.limits.funderLimits, {
            limitId: crypto.randomUUID(), funderKind: "platform", partyId: null, capMinor: null,
          }],
        },
      },
    } : current);
  const updateFunderLimit = (limitId: string, patch: Partial<CampaignContractFunderLimitInput>) =>
    setDraft(current => current && current.document.limits ? {
      ...current,
      document: {
        ...current.document,
        limits: {
          ...current.document.limits,
          funderLimits: current.document.limits.funderLimits.map(limit =>
            limit.limitId === limitId ? { ...limit, ...patch } : limit),
        },
      },
    } : current);
  const removeFunderLimit = (limitId: string) =>
    setDraft(current => current && current.document.limits ? {
      ...current,
      document: {
        ...current.document,
        limits: {
          ...current.document.limits,
          funderLimits: current.document.limits.funderLimits.filter(limit => limit.limitId !== limitId),
        },
      },
    } : current);

  const save = () => {
    if (!snapshot || !draft || busy) return;
    const document = normalizeContractDocumentForSave(draft.document);
    const market = draft.market.trim() || null;
    const expectedRevision = snapshot.campaignRevision;
    void run(async active => {
      const next = await api.save(campaignId, {
        expectedRevision, name: draft.name.trim(), effectiveFrom: draft.effectiveFrom,
        effectiveTo: draft.effectiveTo ?? null, market, document,
      });
      if (!active()) return;
      const reloaded = await api.read(campaignId);
      if (!active()) return;
      if (reloaded.campaignRevision !== next.campaignRevision || reloaded.revisionId !== next.revisionId
          || reloaded.termsFingerprint !== next.termsFingerprint) throw new Error(copy.contractConflict);
      apply(reloaded);
      setNotice(copy.contractSaved);
    });
  };
  const transition = (nextStatus: CampaignContractLifecycle) => {
    if (!snapshot || !snapshot.revisionId || busy || dirty) return;
    const revisionId = snapshot.revisionId;
    const expectedRevision = snapshot.campaignRevision;
    void run(async active => {
      const result = await api.transition(campaignId, {
        expectedRevision, revisionId, nextStatus, reason: reason.trim() || null,
      });
      if (!active()) return;
      const reloaded = await api.read(campaignId);
      if (!active()) return;
      if (reloaded.campaignRevision !== result.snapshot.campaignRevision
          || reloaded.revisionId !== result.snapshot.revisionId
          || reloaded.lifecycle !== result.snapshot.lifecycle
          || reloaded.termsFingerprint !== result.snapshot.termsFingerprint)
        throw new Error(copy.contractConflict);
      apply(reloaded);
      setReason("");
    });
  };

  const errorBlock = error === null ? null : <div role="alert" className="space-y-2 rounded-ds border border-border p-3 text-sm text-danger">
    <p>{contractErrorText(error, copy)}</p>
    <Button type="button" tone="secondary" disabled={busy} onClick={() => void load()}>{copy.contractReload}</Button>
  </div>;

  if (!snapshot || !draft) {
    return <section className="space-y-3" dir={locale.direction} lang={locale.culture} data-testid="campaign-contract-editor">
      {busy && <p role="status">{copy.contractLoading}</p>}
      {errorBlock}
      {onExit && <Button type="button" tone="secondary" disabled={busy} onClick={onExit}>{copy.contractExit}</Button>}
    </section>;
  }

  if (tab === "audience") {
    const scope: CampaignCustomerTreeScope = { campaignId, owner };
    return <section className="space-y-3" dir={locale.direction} lang={locale.culture} data-testid="campaign-contract-editor">
      <Button type="button" tone="secondary" onClick={() => { setTab("document"); void load(); }}>{copy.contractDocumentTab}</Button>
      <CampaignCustomerTreeEditor scope={scope} authorityKey={authorityKey} request={request} onExit={() => { setTab("document"); void load(); }} />
    </section>;
  }

  const limits = draft.document.limits;
  const valid = validateContractDraftInput({
    name: draft.name, effectiveFrom: draft.effectiveFrom, effectiveTo: draft.effectiveTo,
    market: draft.market, document: normalizeContractDocumentForSave(draft.document),
  });
  const remainingOverrides = draft.document.benefits
    .map((benefit, index) => ({ benefit, index }))
    .filter(({ benefit }) => !draft.document.fundingPlans.some(plan =>
      plan.planScope === "benefit_override" && plan.benefitId === benefit.benefitId));

  return <section className="min-w-0 space-y-4 rounded-ds border border-border bg-surface p-4" dir={locale.direction} lang={locale.culture} data-testid="campaign-contract-editor">
    <header className="flex flex-wrap items-center justify-between gap-2">
      <div className="min-w-0 space-y-1">
        <h1 className="break-words text-lg font-semibold">{draft.name || copy.contractName}</h1>
        <p className="text-sm text-muted">
          {copy.contractLifecycle}: {copy[statusKey[snapshot.lifecycle]]} — {copy.contractRevisionNumber}: {snapshot.revisionNumber} — {copy.contractCampaignRevision}: {snapshot.campaignRevision}
        </p>
      </div>
      <div className="flex flex-wrap gap-2">
        <Button type="button" tone="secondary" disabled={busy || dirty} onClick={() => setTab("audience")} data-testid="campaign-contract-audience">{copy.contractCustomerTab}</Button>
        {onExit && <Button type="button" tone="secondary" disabled={busy} onClick={onExit}>{copy.contractExit}</Button>}
      </div>
    </header>
    {notice && <p role="status" className="text-sm text-muted">{notice}</p>}
    <div className="grid gap-3 sm:grid-cols-2">
      <Field id="contract-name" label={copy.contractName}>
        <Input value={draft.name} maxLength={256} disabled={busy}
          onChange={event => setDraft(current => current ? { ...current, name: event.target.value } : current)} />
      </Field>
      <Field id="contract-market" label={copy.contractMarket}>
        <Input value={draft.market} maxLength={16} dir="ltr" disabled={busy}
          onChange={event => setDraft(current => current ? { ...current, market: event.target.value } : current)} />
      </Field>
      <CommercialCampaignDateTime id="contract-from" label={copy.contractEffectiveFrom} value={draft.effectiveFrom} disabled={busy}
        onChange={value => setDraft(current => current ? { ...current, effectiveFrom: value } : current)} />
      <CommercialCampaignDateTime id="contract-to" label={copy.contractEffectiveTo} value={draft.effectiveTo ?? ""} disabled={busy}
        onChange={value => setDraft(current => current ? { ...current, effectiveTo: value || null } : current)} />
      <Field id="contract-currency" label={copy.contractCurrency}>
        <Input value={draft.document.currency} maxLength={3} dir="ltr" disabled={busy}
          onChange={event => updateDocument({ currency: event.target.value.toUpperCase() })} />
      </Field>
      <CommercialCampaignDateTime id="contract-deadline" label={copy.contractParticipationDeadline}
        value={draft.document.participationDeadline ?? ""} disabled={busy}
        onChange={value => updateDocument({ participationDeadline: value || null })} />
    </div>

    <section className="space-y-2 rounded-ds border border-border p-3" data-testid="campaign-contract-benefits">
      <h2 className="font-medium">{copy.contractBenefitsTitle}</h2>
      {draft.document.benefits.map((benefit, index) => <div key={benefit.benefitId}
        className="grid gap-2 rounded-ds border border-border p-2 sm:grid-cols-[1fr_1fr_1fr_auto]">
        {isEditableSingleBenefit(benefit) ? <>
          <Field id={"benefit-family-" + index} label={copy.contractBenefitFamily}>
            <Select value={benefit.family ?? ""} disabled={busy} onChange={event => {
              const replacement = newContractBenefit(event.target.value as "percentage_off" | "fixed_amount_off");
              updateBenefit(index, { ...replacement, benefitId: benefit.benefitId });
            }}>
              <option value="percentage_off">{optionLabel("percentage_off")}</option>
              <option value="fixed_amount_off">{optionLabel("fixed_amount_off")}</option>
            </Select>
          </Field>
          {benefit.family === "percentage_off"
            ? <Field id={"benefit-bps-" + index} label={copy.contractPercentageBps}>
              <fieldset disabled={busy}>
                <MoneyInput value={benefit.percentageBps == null ? null : benefit.percentageBps / 100}
                  culture={locale.culture} decimalPlaces={2} suffix="%" testId={"benefit-bps-" + index}
                  onInvalidTextChange={text => { if (text !== null) updateBenefit(index, { percentageBps: null }); }}
                  onChange={(value, valid) => updateBenefit(index, {
                    percentageBps: valid && value !== null ? Math.round(value * 100) : null,
                  })} />
              </fieldset>
            </Field>
            : <>
              <Field id={"benefit-amount-" + index} label={copy.contractAmountMinor}>
                <Input type="number" min={1} step={1} dir="ltr" disabled={busy} value={benefit.amountMinor ?? 0}
                  onChange={event => updateBenefit(index, { amountMinor: Number(event.target.value) })} />
              </Field>
              <Field id={"benefit-fixed-mode-" + index} label={copy.contractFixedMode}>
                <Select value={benefit.fixedMode ?? "total"} disabled={busy} onChange={event => {
                  const fixedMode = event.target.value;
                  updateBenefit(index, { fixedMode, receiptMode: "once" });
                }}>
                  {contractFixedModes.filter(mode => mode !== "repeating_combination").map(mode => <option key={mode} value={mode}>{optionLabel(mode)}</option>)}
                </Select>
              </Field>
            </>}
        </> : <p className="text-xs text-muted sm:col-span-3">
          {optionLabel(benefit.form)} / {optionLabel(benefit.family)} — {copy.contractBenefitReadOnly}
        </p>}
        <div className="flex items-end">
          <Button type="button" tone="secondary" disabled={busy || !isEditableSingleBenefit(benefit)} onClick={() => removeBenefit(benefit.benefitId)}>{copy.contractBenefitRemove}</Button>
        </div>
      </div>)}
      <div className="flex flex-wrap items-end gap-2">
        <Field id="contract-new-benefit-family" label={copy.contractBenefitFamily}>
          <Select value={newFamily} disabled={busy} onChange={event => setNewFamily(event.target.value as "percentage_off" | "fixed_amount_off")}>
            <option value="percentage_off">{optionLabel("percentage_off")}</option>
            <option value="fixed_amount_off">{optionLabel("fixed_amount_off")}</option>
          </Select>
        </Field>
        <Button type="button" tone="secondary" disabled={busy} onClick={() => addBenefit(newFamily)} data-testid="campaign-contract-benefit-add">{copy.contractBenefitAdd}</Button>
      </div>
    </section>

    <section className="space-y-2 rounded-ds border border-border p-3" data-testid="campaign-contract-funding">
      <h2 className="font-medium">{copy.contractFundingTitle}</h2>
      {draft.document.fundingPlans.map(plan => {
        const benefitIndex = plan.benefitId ? draft.document.benefits.findIndex(item => item.benefitId === plan.benefitId) : -1;
        return <div key={plan.planId} className="space-y-2 rounded-ds border border-border p-2">
          <div className="flex flex-wrap items-end justify-between gap-2">
            <p className="text-sm font-medium">
              {plan.planScope === "campaign_default" ? copy.contractPlanDefault
                : copy.contractPlanOverrideFor + " #" + (benefitIndex + 1)}
            </p>
            <div className="flex flex-wrap items-end gap-2">
              <Field id={"plan-mode-" + plan.planId} label={copy.contractPlanMode}>
                <Select value={plan.mode} disabled={busy} onChange={event => changePlanMode(plan.planId, event.target.value)}>
                  {contractPlanModes.map(mode => <option key={mode} value={mode}>{optionLabel(mode)}</option>)}
                </Select>
              </Field>
              {plan.planScope === "benefit_override" && <Button type="button" tone="secondary" disabled={busy}
                onClick={() => removeOverridePlan(plan.planId)}>{copy.contractPlanRemoveOverride}</Button>}
            </div>
          </div>
          <div className="space-y-2">
            {plan.allocations.map(allocation => <div key={allocation.allocationId}
              className="grid gap-2 sm:grid-cols-[1fr_1fr_1fr_auto]">
              <Field id={"alloc-type-" + allocation.allocationId} label={copy.contractAllocationPartyType}>
                <Select value={allocation.partyType} disabled={busy || plan.mode !== "shared"} onChange={event =>
                  updateAllocation(plan.planId, allocation.allocationId, { partyType: event.target.value, partyId: null })}>
                  {(plan.mode === "shared" ? contractPartyTypes : [allocation.partyType]).map(type =>
                    <option key={type} value={type}>{optionLabel(type)}</option>)}
                </Select>
              </Field>
              {allocation.partyType === "partner"
                ? <div className="min-w-0 space-y-1">
                  <span className="text-sm font-medium">{copy.contractAllocationPartner}</span>
                  <PartnerSearchSelect request={request} value={allocation.partyId} culture={locale.culture} disabled={busy}
                    testId={"plan-partner-" + allocation.allocationId}
                    onChange={partyId => updateAllocation(plan.planId, allocation.allocationId, { partyId })} />
                </div>
                : <p className="self-end text-xs text-muted">{optionLabel(allocation.partyType)}</p>}
              {plan.mode === "shared"
                ? <Field id={"alloc-share-" + allocation.allocationId} label={copy.contractAllocationShareBps}>
                  <fieldset disabled={busy}>
                    <MoneyInput value={allocation.shareBps == null ? null : allocation.shareBps / 100}
                      culture={locale.culture} decimalPlaces={2} suffix="%" testId={"alloc-share-" + allocation.allocationId}
                      onInvalidTextChange={text => { if (text !== null) updateAllocation(plan.planId, allocation.allocationId, { shareBps: null }); }}
                      onChange={(value, valid) => updateAllocation(plan.planId, allocation.allocationId, {
                        shareBps: valid && value !== null ? Math.round(value * 100) : null,
                      })} />
                  </fieldset>
                </Field>
                : <p className="self-end text-xs text-muted">{copy.contractAllocationShareBps}: {new Intl.NumberFormat(locale.culture, { style: "percent", maximumFractionDigits: 2 }).format((allocation.shareBps ?? 10000) / 10000)}</p>}
              {plan.mode === "shared" && <div className="flex items-end">
                <Button type="button" tone="secondary" disabled={busy}
                  onClick={() => removeAllocation(plan.planId, allocation.allocationId)}>{copy.contractAllocationRemove}</Button>
              </div>}
            </div>)}
            {plan.mode === "shared" && <Button type="button" tone="secondary" disabled={busy}
              onClick={() => addAllocation(plan.planId)}>{copy.contractAllocationAdd}</Button>}
          </div>
        </div>;
      })}
      <div className="flex flex-wrap items-end gap-2">
        <Field id="contract-override-benefit" label={copy.contractPlanOverrideFor}>
          <Select value={overridePick} disabled={busy || remainingOverrides.length === 0} onChange={event => setOverridePick(event.target.value)}>
            <option value="">—</option>
            {remainingOverrides.map(({ benefit, index }) =>
              <option key={benefit.benefitId} value={benefit.benefitId}>{"#" + (index + 1) + " " + optionLabel(benefit.family ?? benefit.form)}</option>)}
          </Select>
        </Field>
        <Button type="button" tone="secondary" disabled={busy || !remainingOverrides.some(({ benefit }) => benefit.benefitId === overridePick)}
          onClick={() => { addOverridePlan(overridePick); setOverridePick(""); }}>{copy.contractPlanAddOverride}</Button>
      </div>
    </section>

    {limits && <section className="space-y-2 rounded-ds border border-border p-3" data-testid="campaign-contract-limits">
      <h2 className="font-medium">{copy.contractLimitsTitle}</h2>
      <div className="grid gap-3 sm:grid-cols-2 lg:grid-cols-3">
        <Field id="limits-budget-mode" label={copy.contractBudgetMode}>
          <Select value={limits.budgetMode} disabled={busy} onChange={event => {
            const budgetMode = event.target.value;
            updateLimits({ budgetMode, budgetCapMinor: budgetMode === "unlimited" ? null : (limits.budgetCapMinor ?? 0) });
          }}>
            {contractBudgetModes.map(mode => <option key={mode} value={mode}>{optionLabel(mode)}</option>)}
          </Select>
        </Field>
        <Field id="limits-budget-cap" label={copy.contractBudgetCapMinor}>
          <Input type="number" min={0} step={1} dir="ltr" disabled={busy || limits.budgetMode === "unlimited"}
            value={limits.budgetCapMinor ?? ""}
            onChange={event => updateLimits({ budgetCapMinor: parseNullableInt(event.target.value) })} />
        </Field>
        <Field id="limits-max-orders" label={copy.contractMaxCampaignOrders}>
          <Input type="number" min={0} step={1} dir="ltr" disabled={busy} value={limits.maxCampaignOrders ?? ""}
            onChange={event => updateLimits({ maxCampaignOrders: parseNullableInt(event.target.value) })} />
        </Field>
        <Field id="limits-per-customer" label={copy.contractMaxUsesPerCustomer}>
          <Input type="number" min={0} step={1} dir="ltr" disabled={busy} value={limits.maxUsesPerCustomer ?? ""}
            onChange={event => updateLimits({ maxUsesPerCustomer: parseNullableInt(event.target.value) })} />
        </Field>
        <Field id="limits-period" label={copy.contractPerCustomerPeriod}>
          <Select value={limits.perCustomerPeriod || "campaign"} disabled={busy}
            onChange={event => updateLimits({ perCustomerPeriod: event.target.value })}>
            {contractPeriods.map(period => <option key={period} value={period}>{optionLabel(period)}</option>)}
          </Select>
        </Field>
        <Field id="limits-max-monetary" label={copy.contractMaxMonetaryPerOrderMinor}>
          <Input type="number" min={0} step={1} dir="ltr" disabled={busy} value={limits.maxMonetaryPerOrderMinor ?? ""}
            onChange={event => updateLimits({ maxMonetaryPerOrderMinor: parseNullableInt(event.target.value) })} />
        </Field>
        <Field id="limits-claim" label={copy.contractClaimPolicy}>
          <Select value={limits.claimPolicy || "auto"} disabled={busy} onChange={event => {
            const claimPolicy = event.target.value;
            updateLimits({ claimPolicy, couponCode: claimPolicy === "auto" ? null : (limits.couponCode ?? "") });
          }}>
            {contractClaimPolicies.map(policy => <option key={policy} value={policy}>{optionLabel(policy)}</option>)}
          </Select>
        </Field>
        <Field id="limits-coupon" label={copy.contractCouponCode}>
          <Input value={limits.couponCode ?? ""} maxLength={64} dir="ltr" disabled={busy || (limits.claimPolicy || "auto") !== "code"}
            onChange={event => updateLimits({ couponCode: event.target.value === "" ? null : event.target.value })} />
        </Field>
      </div>
      <h3 className="text-sm font-medium">{copy.contractFunderLimitsTitle}</h3>
      {limits.funderLimits.map(limit => <div key={limit.limitId} className="grid gap-2 sm:grid-cols-[1fr_1fr_1fr_auto]">
        <Field id={"funder-kind-" + limit.limitId} label={copy.contractFunderKind}>
          <Select value={limit.funderKind} disabled={busy}
            onChange={event => updateFunderLimit(limit.limitId, { funderKind: event.target.value, partyId: null })}>
            {contractFunderKinds.map(kind => <option key={kind} value={kind}>{optionLabel(kind)}</option>)}
          </Select>
        </Field>
        {limit.funderKind === "partner"
          ? <div className="min-w-0 space-y-1">
            <span className="text-sm font-medium">{copy.contractFunderParty}</span>
            <PartnerSearchSelect request={request} value={limit.partyId} culture={locale.culture} disabled={busy}
              testId={"funder-partner-" + limit.limitId}
              onChange={partyId => updateFunderLimit(limit.limitId, { partyId })} />
          </div>
          : <p className="self-end text-xs text-muted">{optionLabel(limit.funderKind)}</p>}
        <Field id={"funder-cap-" + limit.limitId} label={copy.contractFunderCapMinor}>
          <Input type="number" min={0} step={1} dir="ltr" disabled={busy} value={limit.capMinor ?? ""}
            onChange={event => updateFunderLimit(limit.limitId, { capMinor: parseNullableInt(event.target.value) })} />
        </Field>
        <div className="flex items-end">
          <Button type="button" tone="secondary" disabled={busy}
            onClick={() => removeFunderLimit(limit.limitId)}>{copy.contractFunderRemove}</Button>
        </div>
      </div>)}
      <Button type="button" tone="secondary" disabled={busy} onClick={addFunderLimit}>{copy.contractFunderAdd}</Button>
    </section>}

    {dirty && <p role="status" className="text-sm text-muted">{copy.contractUnsaved}</p>}
    {!valid && <p role="alert" className="text-sm text-danger">{copy.contractValidationError}</p>}
    {errorBlock}
    <div className="flex flex-wrap gap-2">
      <Button type="button" disabled={busy || !valid} onClick={save} data-testid="campaign-contract-save">
        {busy ? copy.contractSaving : copy.contractSave}
      </Button>
      <Button type="button" tone="secondary" disabled={busy} onClick={() => void load()}>{copy.contractReload}</Button>
    </div>
    <div className="grid gap-2 text-xs sm:grid-cols-2">
      <div className="space-y-1">
        <p className="font-medium">{copy.contractPublishBlockers}</p>
        {snapshot.publishBlockers.length > 0
          ? <ul className="list-disc space-y-1 ps-4">{snapshot.publishBlockers.map(code => <li key={code} data-blocker-code={code}>{blockerLabel(code)}</li>)}</ul>
          : <p className="text-muted">{copy.contractNoBlockers}</p>}
      </div>
      <div className="space-y-1">
        <p className="font-medium">{copy.contractActivationBlockers}</p>
        {snapshot.activationBlockers.length > 0
          ? <ul className="list-disc space-y-1 ps-4">{snapshot.activationBlockers.map(code => <li key={code} data-blocker-code={code}>{blockerLabel(code)}</li>)}</ul>
          : <p className="text-muted">{copy.contractNoBlockers}</p>}
      </div>
    </div>
    {snapshot.revisionId && nextCampaignContractStatuses(snapshot.lifecycle).length > 0
      && <section className="space-y-2 rounded-ds border border-border p-3" data-testid="campaign-contract-transitions">
        <h2 className="font-medium">{copy.contractTransitionsTitle}</h2>
        <Field id="contract-transition-reason" label={copy.contractTransitionReason}>
          <Input value={reason} maxLength={256} disabled={busy} onChange={event => setReason(event.target.value)} />
        </Field>
        <div className="flex flex-wrap gap-2">
          {nextCampaignContractStatuses(snapshot.lifecycle).map(next =>
            <Button key={next} type="button" tone="secondary" disabled={busy || dirty || (next === "published" && snapshot.publishBlockers.length > 0) || (next === "active" && snapshot.activationBlockers.length > 0)} onClick={() => transition(next)}
              data-testid={"campaign-contract-transition-" + next}>{transitionText(copy, next)}</Button>)}
        </div>
      </section>}
  </section>;
}
