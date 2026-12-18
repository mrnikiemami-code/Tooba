"use client";

/**
 * TOOBA OWNER-PARTICIPATION-FUNDING-FINAL — Participation & Funding tab (preview only).
 *
 * One canonical funding plan per campaign (exact 100%, never coerced), per-benefit effective
 * summaries with explicit overrides, per-gift valuation authority and a paginated seller
 * participation table. Nothing here writes, reserves, notifies or settles.
 */

import { useMemo, useState } from "react";
import dayjs from "dayjs";
import { Badge, Button, Field, Input, MessageBox, MoneyInput, Select } from "../../../../design-system";
import { JalaliDatePicker } from "../../../../design-system/app-data-grid/jalali-date-picker";
import { useRegistryLocale } from "../../../../lib/i18n/locale-context.tsx";
import { resolveRegistryFixtureLabel } from "../../../../lib/i18n/registry-locale-model.ts";
import { promotionPreviewMessagesFor, promotionPreviewText } from "../../../../lib/i18n/promotion-preview-messages.ts";
import { PREVIEW_OFFERS } from "./preview-fixtures-catalog.ts";
import {
  previewBudgetAvailable, previewDefaultFinalLimits,
  type PreviewEdition,
} from "./preview-model-final-preview.ts";
import {
  previewGiftValuationInputs, previewParticipationConsequence, previewParticipationDeadlineIssues,
  previewSellerLabels,
  type PreviewParticipationCandidate, type PreviewParticipationConsequence, type PreviewParticipationIssueCode,
  type PreviewParticipationRole, type PreviewSellerResponse,
} from "./preview-model-participation.ts";
import {
  PREVIEW_PARTNER_REFERENCES, previewEffectiveFunding, previewFundingAllocationId, previewFundingAllowedModes,
  previewFundingContextOf, previewFundingModeParty, previewGiftRowsBlocking, previewGiftValuationRows,
  previewNewFundingPlanV2, previewParseShareBps, previewValidateFundingPlan,
  type PreviewFundingAllocationV2, type PreviewFundingContext, type PreviewFundingIssueCode,
  type PreviewFundingPlanV2, type PreviewFundingPartyType, type PreviewFundingMode,
  type PreviewPartnerReference,
} from "./preview-funding-model.ts";
import type { PreviewFundingSplit } from "./preview-model-money.ts";
import { useSellerDisplayNames } from "./preview-item-scope-resolution.ts";
import type { PreviewCampaign } from "./preview-model.ts";
import type { PreviewReward } from "./preview-model-rewards.ts";

type Messages = ReturnType<typeof promotionPreviewMessagesFor>;

const PARTICIPATION_PAGE_SIZE = 8;

const ISSUE_KEYS = {
  "funding-plan-missing": "fundingIssuePlanMissing",
  "funding-mode-unknown": "fundingIssueModeUnknown",
  "funding-share-empty": "fundingIssueShareEmpty",
  "funding-share-invalid": "fundingIssueShareInvalid",
  "funding-share-negative": "fundingIssueShareNegative",
  "funding-share-over": "fundingIssueShareOver",
  "funding-share-integer": "fundingIssueShareInteger",
  "funding-share-unsafe": "fundingIssueShareUnsafe",
  "funding-total": "fundingIssueTotal",
  "funding-zero": "fundingIssueZero",
  "funding-single-active": "fundingIssueSingleActive",
  "funding-duplicate-identity": "fundingIssueDuplicateIdentity",
  "funding-duplicate-role": "fundingIssueDuplicateRole",
  "funding-role-mismatch": "fundingIssueRoleMismatch",
  "funding-unknown-party": "fundingIssueUnknownParty",
  "funding-agreement-required": "fundingIssueAgreement",
  "funding-seller-unavailable": "fundingIssueSellerUnavailable",
  "funding-unauthorized": "fundingIssueUnauthorized",
  "funding-multi-partner-unsupported": "fundingIssueMultiPartner",
} as const satisfies Record<PreviewFundingIssueCode, keyof Messages>;

const PARTICIPATION_ISSUE_KEYS = {
  "participation-deadline-missing": "participationDeadlineMissing",
  "participation-deadline-invalid": "participationDeadlineInvalid",
  "participation-deadline-after-start": "participationDeadlineAfterStart",
  "participation-candidates-pending": "participationIssueCandidatesPending",
  "participation-no-accepted-sellers": "participationIssueNoAccepted",
} as const satisfies Record<PreviewParticipationIssueCode, keyof Messages>;

const ROLE_KEYS = {
  selling: "participationRoleSelling",
  "gift-supplier": "participationRoleGiftSupplier",
} as const satisfies Record<PreviewParticipationRole, keyof Messages>;

const MODE_KEYS = {
  platform: "fundingModePlatform",
  seller: "fundingModeSeller",
  partner: "fundingModePartner",
  shared: "fundingModeShared",
} as const satisfies Record<PreviewFundingMode, keyof Messages>;

type CandidateStatus = "accepted" | "pending" | "declined" | "noResponse" | "changed";

const STATUS_KEYS = {
  accepted: "participationStatusAccepted",
  pending: "participationStatusPending",
  declined: "participationStatusRejected",
  noResponse: "participationStatusNoResponse",
  changed: "participationStatusChanged",
} as const satisfies Record<CandidateStatus, keyof Messages>;

export function PreviewFunding({
  campaign, edition, currency, currencyLabel = "", currencyDecimals = 0,
  onPatch, onRewardChange, participation, materialFingerprint,
}: {
  campaign: PreviewCampaign;
  edition: PreviewEdition;
  currency: string;
  currencyLabel?: string;
  currencyDecimals?: number;
  onPatch: (patch: Partial<PreviewCampaign>) => void;
  onRewardChange?: (rewardId: string, updater: (reward: PreviewReward) => PreviewReward) => void;
  participation?: PreviewParticipationConsequence;
  materialFingerprint?: string;
}) {
  const registry = useRegistryLocale();
  const m = promotionPreviewMessagesFor(registry.locale.culture);
  const culture = registry.locale.culture;
  // Calendar authority is the active registry language, never a two-letter guess.
  const jalali = registry.locale.calendar === "jalali";
  const fmt = useMemo(() => new Intl.NumberFormat(culture), [culture]);

  const context = useMemo(
    () => previewFundingContextOf(edition, campaign.ownerSellerId ?? null),
    [edition, campaign.ownerSellerId],
  );
  const planV2 = campaign.fundingPlanV2 ?? null;
  const overridesV2 = campaign.benefitFundingV2 ?? {};
  const limits = campaign.finalLimits ?? previewDefaultFinalLimits();
  const legacyMode = campaign.fundingPlan?.mode;
  const currentMode: PreviewFundingMode = planV2?.mode ?? legacyMode
    ?? (edition === "marketplace-seller" || campaign.ownerSellerId ? "seller" : "platform");
  const allowedModes = previewFundingAllowedModes(context);

  const benefits: PreviewReward[] = Array.isArray(campaign.rules)
    ? (campaign.rules ?? []).flatMap((rule) => rule.rewards)
    : campaign.rewards;
  const giftRewards = benefits.filter((reward) => previewGiftValuationInputs(reward).length > 0);

  const consequence = participation ?? previewParticipationConsequence(campaign, edition);
  const fingerprint = materialFingerprint ?? "";
  const deadlineIssues = previewParticipationDeadlineIssues(campaign, edition);
  const sellerCandidates = consequence.candidates.filter((candidate) => candidate.roles.includes("selling"));
  const sellerOptions = context.ownerSellerId
    ? [{ id: context.ownerSellerId, label: m.fundingPartyDerived }]
    : sellerCandidates.map((candidate) => ({ id: candidate.sellerId, label: candidateLabel(candidate, {}, registry, m) }));

  const moneyText = (minor: number | null): string => {
    if (minor === null || !Number.isFinite(minor)) return m.fundingUnavailable;
    return currencyLabel ? `${fmt.format(minor)} ${currencyLabel}` : fmt.format(minor);
  };
  const percentText = (bps: number): string =>
    new Intl.NumberFormat(culture, { style: "percent", maximumFractionDigits: 2 }).format(bps / 10_000);
  const nextSerial = campaign.fundingRowSerial ?? 1;
  const materializePlan = (mode: PreviewFundingMode) => {
    const plan = previewNewFundingPlanV2(mode, context, nextSerial);
    onPatch({ fundingPlanV2: plan, fundingRowSerial: nextSerial + plan.allocations.length });
  };
  const setDeadline = (iso: string) => {
    onPatch({ participation: { ...(campaign.participation ?? {}), responseDeadline: iso } });
  };

  const campaignValidation = planV2 ? previewValidateFundingPlan(planV2, context) : null;
  const budgetRemaining = previewBudgetAvailable(limits);

  return (
    <section className="min-w-0 space-y-4" data-testid="promotion-preview-funding">
      {/* ——— 1) Campaign funding + compact read-only budget strip ——— */}
      <div className="min-w-0 space-y-2" data-testid="funding-campaign">
        <div>
          <h2 className="text-lg font-black text-foreground">{m.fundingCampaignTitle}</h2>
          <p className="mt-1 max-w-3xl text-xs text-muted">{m.sampleNote} · {m.fundingNoDebt}</p>
        </div>

        <div className="grid gap-1.5 text-[11px] sm:grid-cols-2 lg:grid-cols-4" data-testid="funding-budget">
          {[
            { key: "funding-budget-cap", label: m.fundingBudgetCap, value: limits.budgetMode === "unlimited" ? m.limitsUnlimited : moneyText(limits.budgetMinor) },
            { key: "funding-budget-reserved", label: m.fundingBudgetReserved, value: moneyText(limits.reservedMinor) },
            { key: "funding-budget-consumed", label: m.fundingBudgetConsumed, value: moneyText(limits.consumedMinor) },
            { key: "funding-budget-remaining", label: m.fundingBudgetRemaining, value: budgetRemaining === null ? m.limitsUnlimited : moneyText(budgetRemaining) },
          ].map((row) => (
            <div key={row.key} className="min-w-0 rounded-lg bg-secondary/30 p-2" data-testid={row.key}>
              <p className="text-muted">{row.label}</p>
              <p className="break-words font-bold text-foreground tabular-nums">{row.value}</p>
            </div>
          ))}
        </div>
        <p className="text-[11px] text-muted">{m.fundingBudgetStripTitle} · {m.fundingReadOnlyBudget}</p>

        <PlanEditor
          plan={planV2}
          mode={currentMode}
          modeSource={planV2 ? "authored" : "derived"}
          context={context}
          allowedModes={allowedModes}
          messages={m}
          culture={culture}
          sellerOptions={sellerOptions}
          serial={nextSerial}
          testId="funding-campaign"
          onCreate={materializePlan}
          onChange={(plan) => onPatch({ fundingPlanV2: plan })}
          onSerial={(serial) => onPatch({ fundingRowSerial: serial })}
          validation={campaignValidation}
          percentText={percentText}
        />
        {planV2 ? (
          <p className="text-[11px] text-muted">
            {m.fundingCostBasis} · {m.fundingCostAfterCaps}
          </p>
        ) : null}
      </div>

      {/* ——— 2) Per-benefit effective funding ——— */}
      <BenefitFundingTable
        benefits={benefits}
        campaign={{ fundingPlanV2: planV2, benefitFundingV2: overridesV2 }}
        overrides={overridesV2}
        context={context}
        messages={m}
        percentText={percentText}
        campaignMode={currentMode}
        campaignPlan={planV2}
        sellerOptions={sellerOptions}
        serial={nextSerial}
        onPatch={onPatch}
      />

      {/* ——— 3) Gift valuation (only when gifts exist) ——— */}
      {giftRewards.length > 0 ? (
        <GiftValuationBlock
          rewards={giftRewards}
          campaign={campaign}
          context={context}
          messages={m}
          culture={culture}
          currency={currency}
          currencyDecimals={currencyDecimals}
          moneyText={moneyText}
          onRewardChange={onRewardChange}
        />
      ) : null}

      {/* ——— 4) Seller participation ——— */}
      <ParticipationBlock
        campaign={campaign}
        consequence={consequence}
        deadlineIssues={deadlineIssues}
        fingerprint={fingerprint}
        messages={m}
        culture={culture}
        registry={registry}
        jalali={jalali}
        fmt={fmt}
        onDeadline={setDeadline}
        onPatch={onPatch}
      />
    </section>
  );
}

/* ————————————————————— plan editor ————————————————————— */

function PlanEditor({
  plan, mode, modeSource, context, allowedModes, messages, culture, sellerOptions, serial, testId,
  validation, percentText, onCreate, onChange, onSerial, compact = false,
}: {
  plan: PreviewFundingPlanV2 | null;
  mode: PreviewFundingMode;
  modeSource: "authored" | "derived" | "override";
  context: PreviewFundingContext;
  allowedModes: PreviewFundingMode[];
  messages: Messages;
  culture: string;
  sellerOptions: ReadonlyArray<{ id: string; label: string }>;
  serial: number;
  testId: string;
  validation: ReturnType<typeof previewValidateFundingPlan> | null;
  percentText: (bps: number) => string;
  onCreate: (mode: PreviewFundingMode) => void;
  onChange: (plan: PreviewFundingPlanV2) => void;
  onSerial: (serial: number) => void;
  compact?: boolean;
}) {
  const registry = useRegistryLocale();
  const [pendingMode, setPendingMode] = useState<PreviewFundingMode | null>(null);
  const [addRole, setAddRole] = useState<PreviewFundingPartyType | "">("");

  const requestMode = (next: PreviewFundingMode) => {
    if (next === mode) return;
    if (!plan || plan.allocations.every((row) => row.shareRaw === null && row.shareBps === null)) { onCreate(next); return; }
    setPendingMode(next);
  };

  const rowIssues = (row: PreviewFundingAllocationV2): PreviewFundingIssueCode | null =>
    validation?.issues.find((issue) => issue.allocationId === row.id)?.code ?? null;
  const planIssues = validation ? validation.issues.filter((issue) => !issue.allocationId) : [];

  const updateRow = (id: string, patch: Partial<PreviewFundingAllocationV2>) => {
    if (!plan) return;
    onChange({ ...plan, allocations: plan.allocations.map((row) => (row.id === id ? { ...row, ...patch } : row)) });
  };
  const removeRow = (id: string) => {
    if (!plan) return;
    onChange({ ...plan, allocations: plan.allocations.filter((row) => row.id !== id) });
  };

  const roleAllowed = (role: PreviewFundingPartyType): boolean => {
    if (role === "seller" && context.edition === "single-store") return false;
    if (role === "platform" && context.edition === "marketplace-seller" && !context.sellerAuthorized) return false;
    return true;
  };
  const usedRoles = new Set((plan?.allocations ?? []).map((row) => row.partyType));
  const addableRoles = (["platform", "seller", "partner"] as PreviewFundingPartyType[])
    .filter((role) => roleAllowed(role) && !usedRoles.has(role));
  const addRow = () => {
    if (!plan || addRole === "") return;
    const role = addRole;
    const partyId = role === "platform"
      ? (context.edition === "single-store" ? context.storePartyId ?? "store" : "platform")
      : role === "seller" ? (context.ownerSellerId ?? null) : null;
    onChange({
      ...plan,
      allocations: [...plan.allocations, { id: previewFundingAllocationId(serial, role), partyType: role, partyId, shareBps: null, shareRaw: null }],
    });
    onSerial(serial + 1);
    setAddRole("");
  };

  const derived = previewFundingModeParty(mode, context);
  const singleParty = mode !== "shared";
  const sellerPicker = mode === "seller" && !context.ownerSellerId;

  return (
    <div className="min-w-0 space-y-2 rounded-ds border border-border p-2" data-testid={testId}>
      <div className="flex flex-wrap items-center justify-between gap-1">
        <p className="text-sm font-bold text-foreground">{messages.fundingPartyLabel}</p>
        <Badge tone="info">
          {context.edition === "single-store" ? messages.fundingEditionSingle : messages.fundingEditionMarket}
        </Badge>
      </div>

      <Field id={`${testId}-mode`} label={messages.fundingRoleSelect}>
        <Select value={mode} data-testid={`${testId}-mode`} onChange={(event) => requestMode(event.target.value as PreviewFundingMode)}>
          {allowedModes.map((option) => <option key={option} value={option}>{messages[MODE_KEYS[option]]}</option>)}
        </Select>
      </Field>

      {singleParty && derived && !sellerPicker ? (
        <div className="flex flex-wrap items-center gap-2 rounded-lg bg-secondary/30 p-2" data-testid={`${testId}-derived`}>
          <span className="text-[11px] text-muted">{messages.fundingPartyDerived}:</span>
          <span className="break-all text-xs font-bold text-foreground">
            {mode === "partner"
              ? (plan?.allocations[0]?.partyId
                ? partnerLabel(plan.allocations[0].partyId, registry, messages)
                : messages.fundingPartnerPick)
              : partyLabel(derived.partyType, derived.partyId, sellerOptions, messages)}
          </span>
          <Badge tone="neutral">{percentText(10_000)}</Badge>
          {mode === "partner" && plan?.allocations[0]?.partyId ? (
            <Badge tone={partnerReference(plan.allocations[0].partyId)?.agreement === "approved" ? "success" : "danger"}>
              {agreementLabel(partnerReference(plan.allocations[0].partyId)?.agreement, messages)}
            </Badge>
          ) : null}
        </div>
      ) : null}

      {sellerPicker && plan ? (
        <div className="rounded-lg bg-secondary/30 p-2" data-testid={`${testId}-seller-pick`}>
          <Field id={`${testId}-seller`} label={messages.participationColName}>
            <Select value={plan.allocations[0]?.partyId ?? ""} data-testid={`${testId}-seller`}
              onChange={(event) => updateRow(plan.allocations[0]!.id, { partyId: event.target.value || null })}>
              <option value="">{messages.participationNameUnavailable}</option>
              {sellerOptions.map((option) => <option key={option.id} value={option.id}>{option.label}</option>)}
            </Select>
          </Field>
        </div>
      ) : null}

      {singleParty && mode === "partner" && plan ? (
        <div className="grid gap-1 rounded-lg border border-border p-1.5 sm:grid-cols-[minmax(0,1fr)_auto] sm:items-end">
          <Field id={`${testId}-partner`} label={messages.fundingPartnerPick}>
            <Select value={plan.allocations[0]?.partyId ?? ""} data-testid={`${testId}-partner`}
              onChange={(event) => updateRow(plan.allocations[0]!.id, { partyId: event.target.value || null })}>
              <option value="">{messages.fundingPartnerPick}</option>
              {PREVIEW_PARTNER_REFERENCES.map((item) => (
                <option key={item.id} value={item.id}>{partnerLabel(item.id, registry, messages)}</option>
              ))}
            </Select>
          </Field>
          <div className="pb-2">
            <Badge tone={partnerReference(plan.allocations[0]?.partyId ?? null)?.agreement === "approved" ? "success" : "warning"}
              data-testid={`${testId}-partner-agreement`}>
              {messages.fundingAgreement}: {agreementLabel(partnerReference(plan.allocations[0]?.partyId ?? null)?.agreement, messages)}
            </Badge>
          </div>
        </div>
      ) : null}

      {!singleParty && plan ? (
        <div className="min-w-0 overflow-x-auto">
          <table className="w-full min-w-[34rem] border-collapse text-[11px]">
            <thead>
              <tr className="text-muted">
                <th className="px-1.5 py-1 text-start font-bold">{messages.fundingPartyType}</th>
                <th className="px-1.5 py-1 text-start font-bold">{messages.fundingPartyIdentity}</th>
                <th className="px-1.5 py-1 text-start font-bold">{messages.fundingShareField}</th>
                <th className="px-1.5 py-1 text-start font-bold" />
              </tr>
            </thead>
            <tbody>
              {plan.allocations.map((row) => {
                const issue = rowIssues(row);
                return (
                  <tr key={row.id} className="border-t border-border align-top" data-testid={`${testId}-row-${row.id}`}>
                    <td className="px-1.5 py-1.5">
                      <Select value={row.partyType} aria-label={messages.fundingPartyType} data-testid={`${testId}-row-${row.id}-role`}
                        onChange={(event) => {
                          const partyType = event.target.value as PreviewFundingPartyType;
                          updateRow(row.id, {
                            partyType,
                            partyId: partyType === "platform"
                              ? (context.edition === "single-store" ? context.storePartyId ?? "store" : "platform")
                              : partyType === "seller" ? (context.ownerSellerId ?? null) : null,
                          });
                        }}>
                        {(["platform", "seller", "partner"] as PreviewFundingPartyType[])
                          .filter((role) => role === row.partyType || !(plan.allocations.some((item) => item.id !== row.id && item.partyType === role && item.partyId)))
                          .filter((role) => role !== "seller" || context.edition !== "single-store")
                          .map((role) => <option key={role} value={role}>{messages[MODE_KEYS[role]]}</option>)}
                      </Select>
                    </td>
                    <td className="px-1.5 py-1.5">
                      {row.partyType === "partner" ? (
                        <Select value={row.partyId ?? ""} aria-label={messages.fundingPartnerPick} data-testid={`${testId}-row-${row.id}-party`}
                          onChange={(event) => updateRow(row.id, { partyId: event.target.value || null })}>
                          <option value="">{messages.fundingPartnerPick}</option>
                          {PREVIEW_PARTNER_REFERENCES.map((item) => (
                            <option key={item.id} value={item.id}>{partnerLabel(item.id, registry, messages)}</option>
                          ))}
                        </Select>
                      ) : row.partyType === "seller" ? (
                        sellerOptions.length > 0 && !context.ownerSellerId ? (
                          <Select value={row.partyId ?? ""} aria-label={messages.participationColName} data-testid={`${testId}-row-${row.id}-party`}
                            onChange={(event) => updateRow(row.id, { partyId: event.target.value || null })}>
                            <option value="">{messages.participationNameUnavailable}</option>
                            {sellerOptions.map((option) => <option key={option.id} value={option.id}>{option.label}</option>)}
                          </Select>
                        ) : (
                          <span className="break-all text-foreground">
                            {row.partyId ? partyLabel("seller", row.partyId, sellerOptions, messages) : messages.fundingSellerDerived}
                          </span>
                        )
                      ) : (
                        <span className="break-all text-foreground">
                          {partyLabel("platform", row.partyId, sellerOptions, messages)}
                        </span>
                      )}
                    </td>
                    <td className="px-1.5 py-1.5">
                      <Input type="text" inputMode="decimal" dir="ltr" className="!min-h-9 !text-center tabular-nums"
                        aria-label={messages.fundingShareField} aria-invalid={Boolean(issue) || undefined}
                        data-testid={`${testId}-row-${row.id}-share`}
                        value={row.shareRaw ?? (row.shareBps === null ? "" : String(row.shareBps / 100))}
                        onChange={(event) => {
                          const raw = event.target.value;
                          const parsed = previewParseShareBps(raw);
                          updateRow(row.id, { shareRaw: raw, shareBps: parsed.bps });
                        }} />
                      {issue ? (
                        <p className="mt-0.5 text-[10px] text-danger" data-testid={`${testId}-row-${row.id}-issue`}>
                          {messages[ISSUE_KEYS[issue]]}
                        </p>
                      ) : null}
                    </td>
                    <td className="px-1.5 py-1.5 text-end">
                      <Button type="button" tone="ghost" className="px-1.5 text-[11px] text-danger"
                        data-testid={`${testId}-row-${row.id}-remove`} onClick={() => removeRow(row.id)}>{messages.remove}</Button>
                    </td>
                  </tr>
                );
              })}
            </tbody>
          </table>
        </div>
      ) : null}

      {!singleParty && plan ? (
        <div className="flex flex-wrap items-end gap-2">
          {addableRoles.length > 0 ? (
            <>
              <div className="min-w-[10rem]">
                <Field id={`${testId}-add-role`} label={messages.fundingRoleSelect}>
                  <Select value={addRole} data-testid={`${testId}-add-role`} onChange={(event) => setAddRole(event.target.value as PreviewFundingPartyType | "")}>
                    <option value="">{messages.fundingRoleSelect}</option>
                    {addableRoles.map((role) => <option key={role} value={role}>{messages[MODE_KEYS[role]]}</option>)}
                  </Select>
                </Field>
              </div>
              <Button type="button" tone="secondary" className="min-h-9 px-2 text-[11px]" disabled={addRole === ""}
                data-testid={`${testId}-add`} onClick={addRow}>{messages.fundingAddRowAction}</Button>
            </>
          ) : null}
        </div>
      ) : null}

      {validation ? (
        <div className="space-y-0.5" data-testid={`${testId}-total`}>
          <p className={validation.ok ? "text-[11px] font-bold text-success" : "text-[11px] font-bold text-danger"} data-testid={`${testId}-total-status`}>
            {validation.ok
              ? messages.fundingTotalOk
              : validation.totalBps === 10_000
                // The shares already sum to exactly 100%; only a row issue keeps it unsettled, so the
                // status must say that — it must never claim the total is wrong when it is 100%.
                ? promotionPreviewText(messages.fundingTotalCompletePending, { total: new Intl.NumberFormat(culture, { maximumFractionDigits: 2 }).format(100) })
                : promotionPreviewText(messages.fundingTotalStatus, { total: new Intl.NumberFormat(culture, { maximumFractionDigits: 2 }).format(validation.totalBps / 100) })}
          </p>
          {planIssues.map((issue) => (
            <p key={issue.code} className="text-[11px] text-danger">{messages[ISSUE_KEYS[issue.code]]}</p>
          ))}
          {!validation.ok ? <p className="text-[11px] text-warning">{messages.fundingBlockedHint}</p> : null}
        </div>
      ) : (
        <p className="text-[11px] text-muted" data-testid={`${testId}-total-status`}>
          {modeSource === "derived" ? messages.fundingNoNormalize : null}
        </p>
      )}

      {!compact ? <p className="text-[11px] text-muted">{messages.fundingNoNormalize}</p> : null}

      <MessageBox
        open={pendingMode !== null}
        title={messages.fundingModeChangeConfirmAction}
        text={messages.fundingModeChangeConfirm}
        testId={`${testId}-mode-confirm`}
        onClose={() => setPendingMode(null)}
        actions={(
          <>
            <Button type="button" tone="secondary" data-testid={`${testId}-mode-cancel`} onClick={() => setPendingMode(null)}>
              {messages.fundingModeChangeCancel}
            </Button>
            <Button type="button" data-testid={`${testId}-mode-apply`} onClick={() => {
              const next = pendingMode;
              setPendingMode(null);
              if (next) onCreate(next);
            }}>
              {messages.fundingModeChangeConfirmAction}
            </Button>
          </>
        )}
      />
    </div>
  );
}

/* ————————————————————— per-benefit table ————————————————————— */

function BenefitFundingTable({
  benefits, campaign, overrides, context, messages, percentText, campaignMode, campaignPlan,
  sellerOptions, serial, onPatch,
}: {
  benefits: PreviewReward[];
  campaign: { fundingPlanV2: PreviewFundingPlanV2 | null; benefitFundingV2: Record<string, PreviewFundingPlanV2> };
  overrides: Record<string, PreviewFundingPlanV2>;
  context: PreviewFundingContext;
  messages: Messages;
  percentText: (bps: number) => string;
  campaignMode: PreviewFundingMode;
  campaignPlan: PreviewFundingPlanV2 | null;
  sellerOptions: ReadonlyArray<{ id: string; label: string }>;
  serial: number;
  onPatch: (patch: Partial<PreviewCampaign>) => void;
}) {
  const [editing, setEditing] = useState<string | null>(null);
  const [resetId, setResetId] = useState<string | null>(null);
  const [editorSerial, setEditorSerial] = useState(serial);
  const registry = useRegistryLocale();
  const culture = registry.locale.culture;

  const defaultSplit = campaignPlan
    ? (previewValidateFundingPlan(campaignPlan, context).ok ? splitOf(campaignPlan) : null)
    : null;

  const setOverride = (benefitId: string, plan: PreviewFundingPlanV2 | undefined) => {
    const map = { ...overrides };
    if (plan) map[benefitId] = plan;
    else delete map[benefitId];
    onPatch({ benefitFundingV2: map });
  };

  return (
    <div className="min-w-0 space-y-2" data-testid="funding-benefits">
      <h2 className="text-lg font-black text-foreground">{messages.fundingPerBenefitTitle}</h2>
      <p className="text-[11px] text-muted">{messages.fundingSellerRoleNote}</p>
      {benefits.length === 0 ? <p className="text-[11px] text-muted">{messages.issueNoBenefits}</p> : null}
      {benefits.length > 0 ? (
        <div className="min-w-0 overflow-x-auto">
          <table className="w-full min-w-[40rem] border-collapse text-[11px]">
            <thead>
              <tr className="text-muted">
                <th className="px-1.5 py-1 text-start font-bold">{messages.fundingBenefitColumn}</th>
                <th className="px-1.5 py-1 text-start font-bold">{messages.fundingDefaultColumn}</th>
                <th className="px-1.5 py-1 text-start font-bold">{messages.fundingEffectiveColumn}</th>
                <th className="px-1.5 py-1 text-start font-bold">{messages.fundingStatusColumn}</th>
                <th className="px-1.5 py-1 text-start font-bold" />
              </tr>
            </thead>
            <tbody>
              {benefits.map((reward) => {
                const effective = previewEffectiveFunding(
                  { fundingPlanV2: campaign.fundingPlanV2, benefitFundingV2: campaign.benefitFundingV2, benefitId: reward.id },
                  context,
                  reward.funding,
                );
                const isOverride = Boolean(overrides[reward.id]);
                const status = !effective.ok
                  ? messages.fundingStatusInvalid
                  : isOverride ? messages.fundingStatusCustom : messages.fundingStatusInherited;
                const tone = !effective.ok ? "danger" : isOverride ? "info" : "neutral";
                const effectiveText = reward.kind === "loyalty-points"
                  ? messages.fundingPointsNotValued
                  : !effective.ok ? messages.fundingIssueTotal : splitTextOf(effective.split, messages, percentText);
                return (
                  <tr key={reward.id} className="border-t border-border align-top" data-testid={`funding-benefit-${reward.id}`}>
                    <td className="px-1.5 py-1.5">
                      <p className="font-bold text-foreground">{benefitTitle(reward, messages, culture)}</p>
                      <p className="text-muted">{benefitSummary(reward, culture, messages)}</p>
                    </td>
                    <td className="px-1.5 py-1.5 text-muted">{defaultSplit ? splitTextOf(defaultSplit, messages, percentText) : messages.fundingStatusInherited}</td>
                    <td className="px-1.5 py-1.5 break-words text-foreground">{effectiveText}</td>
                    <td className="px-1.5 py-1.5"><Badge tone={tone}>{status}</Badge></td>
                    <td className="px-1.5 py-1.5">
                      <span className="flex flex-wrap gap-1">
                        <Button type="button" tone="secondary" className="min-h-8 px-2 text-[11px]"
                          data-testid={`funding-benefit-${reward.id}-edit`} onClick={() => setEditing(editing === reward.id ? null : reward.id)}>
                          {messages.fundingEditAction}
                        </Button>
                        {isOverride ? (
                          <Button type="button" tone="ghost" className="min-h-8 px-2 text-[11px] text-danger"
                            data-testid={`funding-benefit-${reward.id}-reset`} onClick={() => setResetId(reward.id)}>
                            {messages.fundingResetAction}
                          </Button>
                        ) : null}
                      </span>
                    </td>
                  </tr>
                );
              })}
            </tbody>
          </table>
        </div>
      ) : null}

      {editing ? (() => {
        const reward = benefits.find((item) => item.id === editing);
        if (!reward) return null;
        const existing = overrides[editing];
        const plan = existing ?? (campaignPlan
          ? { ...structuredClone(campaignPlan), allocations: structuredClone(campaignPlan.allocations) }
          : null);
        const mode = plan?.mode ?? campaignMode;
        const validation = plan ? previewValidateFundingPlan(plan, context) : null;
        return (
          <div data-testid={`funding-benefit-editor-${editing}`}>
            <PlanEditor
              plan={plan ?? null}
              mode={mode}
              modeSource={existing ? "override" : "derived"}
              context={context}
              allowedModes={previewFundingAllowedModes(context)}
              messages={messages}
              culture={culture}
              sellerOptions={sellerOptions}
              serial={editorSerial}
              testId={`funding-benefit-editor-${editing}`}
              validation={validation}
              percentText={percentText}
              compact
              onCreate={(mode) => {
                const next = previewNewFundingPlanV2(mode, context, editorSerial);
                setEditorSerial(editorSerial + next.allocations.length);
                setOverride(editing, next);
              }}
              onChange={(next) => setOverride(editing, next)}
              onSerial={(next) => setEditorSerial(next)}
            />
            {!existing ? (
              <p className="mt-1 text-[11px] text-muted">{messages.fundingOverride}</p>
            ) : null}
          </div>
        );
      })() : null}

      {campaignPlan ? null : (
        <p className="text-[11px] text-muted" data-testid="funding-benefits-legacy-note">
          {messages.fundingNoNormalize} · {messages.fundingNoDebt}
        </p>
      )}

      <MessageBox
        open={resetId !== null}
        title={messages.fundingResetAction}
        text={messages.fundingResetConfirm}
        testId="funding-reset-confirm"
        onClose={() => setResetId(null)}
        actions={(
          <>
            <Button type="button" tone="secondary" data-testid="funding-reset-cancel" onClick={() => setResetId(null)}>
              {messages.fundingResetCancel}
            </Button>
            <Button type="button" tone="danger" data-testid="funding-reset-apply" onClick={() => {
              const id = resetId;
              setResetId(null);
              if (id) {
                setOverride(id, undefined);
                setEditing((current) => (current === id ? null : current));
              }
            }}>
              {messages.fundingResetConfirmAction}
            </Button>
          </>
        )}
      />
    </div>
  );
}

/* ————————————————————— gift valuation ————————————————————— */

function GiftValuationBlock({
  rewards, campaign, context, messages, culture, currency, currencyDecimals, moneyText, onRewardChange,
}: {
  rewards: PreviewReward[];
  campaign: PreviewCampaign;
  context: PreviewFundingContext;
  messages: Messages;
  culture: string;
  currency: string;
  currencyDecimals: number;
  moneyText: (minor: number | null) => string;
  onRewardChange?: (rewardId: string, updater: (reward: PreviewReward) => PreviewReward) => void;
}) {
  const suppliers = useMemo(
    () => [...new Set(rewards.flatMap((reward) => previewGiftValuationInputs(reward).map((row) => row.supplierId)).filter((id): id is string => Boolean(id)))],
    [rewards],
  );
  const sellerNames = useSellerDisplayNames(suppliers);
  const registry = useRegistryLocale();

  const supplierLabel = (id: string | null): string => {
    if (!id) return messages.participationNameUnavailable;
    if (sellerNames[id]) return sellerNames[id]!;
    const labels = previewSellerLabels(id);
    const resolved = resolveRegistryFixtureLabel(labels, registry, "");
    return resolved && resolved !== id ? resolved : messages.participationNameUnavailable;
  };

  return (
    <div className="min-w-0 space-y-2" data-testid="gift-valuation">
      <h2 className="text-lg font-black text-foreground">{messages.giftValuationTitle}</h2>
      <p className="max-w-3xl text-[11px] text-muted">{messages.giftValuationPerGiftHint}</p>
      {rewards.map((reward) => {
        const inputs = previewGiftValuationInputs(reward);
        if (inputs.length === 0) return null;
        const effective = previewEffectiveFunding(
          { fundingPlanV2: campaign.fundingPlanV2, benefitFundingV2: campaign.benefitFundingV2, benefitId: reward.id },
          context,
          reward.funding,
        );
        const split = effective.ok ? effective.split : null;
        const marketplaceEditable = Boolean(onRewardChange) && split !== null && split.platformBps > 0 && Boolean(currency);
        const rows = previewGiftValuationRows(inputs, split, reward.design, { marketplaceEditable, currency: currency || null });
        const blocking = previewGiftRowsBlocking(rows);
        return (
          <div key={reward.id} className="min-w-0 space-y-1" data-testid={`gift-valuation-${reward.id}`}>
            <p className="text-xs font-bold text-foreground">{benefitTitle(reward, messages, culture)}</p>
            <div className="min-w-0 overflow-x-auto">
              <table className="w-full min-w-[36rem] border-collapse text-[11px]">
                <thead>
                  <tr className="text-muted">
                    <th className="px-1.5 py-1 text-start font-bold">{messages.giftValuationGiftColumn}</th>
                    <th className="px-1.5 py-1 text-start font-bold">{messages.giftValuationSupplierColumn}</th>
                    <th className="px-1.5 py-1 text-start font-bold">{messages.giftValuationQuantityColumn}</th>
                    <th className="px-1.5 py-1 text-start font-bold">{messages.giftValuationStatusColumn}</th>
                    <th className="px-1.5 py-1 text-start font-bold">{messages.giftValuationValueColumn}</th>
                  </tr>
                </thead>
                <tbody>
                  {rows.map((row) => (
                    <tr key={row.key} className="border-t border-border align-top" data-testid={`gift-row-${row.key}`}>
                      <td className="px-1.5 py-1.5 break-words text-foreground">{giftTitle(row.title, registry, messages)}</td>
                      <td className="px-1.5 py-1.5 break-words text-muted">{supplierLabel(row.supplierId)}</td>
                      <td className="px-1.5 py-1.5 tabular-nums text-muted">{new Intl.NumberFormat(culture).format(row.quantity)}</td>
                      <td className="px-1.5 py-1.5">
                        <Badge tone={giftStatusTone(row.status)}>{giftStatusLabel(row.status, messages)}</Badge>
                      </td>
                      <td className="px-1.5 py-1.5">
                        {row.editable ? (
                          <MoneyInput value={row.amountMinor} culture={culture} decimalPlaces={currencyDecimals}
                            testId={`gift-value-${row.key}`} ariaLabel={messages.giftValuationValueColumn}
                            onChange={(value) => {
                              if (!onRewardChange) return;
                              onRewardChange(reward.id, (current) => {
                                const design = current.design ?? {};
                                const existing = (design.giftValuations ?? []).filter((entry) => entry.key !== row.key);
                                const next = value !== null && Number.isSafeInteger(value) && value > 0
                                  ? [...existing, { key: row.key, amountMinor: value, currency }]
                                  : existing;
                                return { ...current, design: { ...design, giftValuationVersion: 2, giftValuations: next } };
                              });
                            }} />
                        ) : (
                          <span className="text-muted">{row.amountMinor !== null ? moneyText(row.amountMinor) : messages.dash}</span>
                        )}
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
            {blocking ? <p className="text-[11px] text-warning" data-testid={`gift-valuation-blocking-${reward.id}`}>{messages.fundingGiftUnvalued}</p> : null}
          </div>
        );
      })}
    </div>
  );
}

/* ————————————————————— participation ————————————————————— */

function ParticipationBlock({
  campaign, consequence, deadlineIssues, fingerprint, messages, culture, registry, jalali, fmt, onDeadline, onPatch,
}: {
  campaign: PreviewCampaign;
  consequence: PreviewParticipationConsequence;
  deadlineIssues: PreviewParticipationIssueCode[];
  fingerprint: string;
  messages: Messages;
  culture: string;
  registry: ReturnType<typeof useRegistryLocale>;
  jalali: boolean;
  fmt: Intl.NumberFormat;
  onDeadline: (iso: string) => void;
  onPatch: (patch: Partial<PreviewCampaign>) => void;
}) {
  const [search, setSearch] = useState("");
  const [statusFilter, setStatusFilter] = useState<CandidateStatus | "all">("all");
  const [page, setPage] = useState(1);
  const [simulate, setSimulate] = useState<PreviewParticipationCandidate | null>(null);

  const statusOf = (sellerId: string): CandidateStatus => {
    if (consequence.termsChanged.includes(sellerId)) return "changed";
    if (consequence.accepted.includes(sellerId)) return "accepted";
    if (consequence.declined.includes(sellerId)) return "declined";
    if (consequence.noResponse.includes(sellerId)) return "noResponse";
    return "pending";
  };

  const rows = useMemo(() => consequence.candidates.map((candidate) => ({
    candidate,
    status: statusOf(candidate.sellerId),
  })), [consequence]);

  const pageRowsAll = useMemo(() => {
    const query = search.trim().toLocaleLowerCase();
    return rows.filter((row) => {
      if (statusFilter !== "all" && row.status !== statusFilter) return false;
      if (!query) return true;
      const label = candidateLabel(row.candidate, {}, registry, messages);
      return label.toLocaleLowerCase().includes(query);
    });
  }, [rows, search, statusFilter, messages]);

  const pageCount = Math.max(1, Math.ceil(pageRowsAll.length / PARTICIPATION_PAGE_SIZE));
  const safePage = Math.min(page, pageCount);
  const pageRows = pageRowsAll.slice((safePage - 1) * PARTICIPATION_PAGE_SIZE, safePage * PARTICIPATION_PAGE_SIZE);
  const sellerNames = useSellerDisplayNames(pageRows.map((row) => row.candidate.sellerId));

  const setResponse = (sellerId: string, response: PreviewSellerResponse) => {
    const previous = campaign.participation ?? {};
    const responses = { ...(previous.responses ?? {}) };
    if (response === "pending") delete responses[sellerId];
    else responses[sellerId] = response === "accepted" ? { response, acceptedTermsFingerprint: fingerprint } : { response };
    onPatch({ participation: { ...previous, responses } });
    setSimulate(null);
  };

  const counts = {
    accepted: consequence.accepted.length,
    pending: consequence.pending.length,
    declined: consequence.declined.length,
    noResponse: consequence.noResponse.length,
    changed: consequence.termsChanged.length,
  };
  const platformMode = consequence.mode === "platform";

  return (
    <div className="min-w-0 space-y-2 rounded-ds border border-border p-2" data-testid="promotion-preview-participation">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <div>
          <h2 className="text-lg font-black text-foreground">{messages.participationTitle}</h2>
          <p className="mt-1 max-w-3xl text-xs text-muted">{messages.participationIntro}</p>
        </div>
        <Badge tone={platformMode ? "info" : "neutral"}>
          {consequence.mode === "implicit-store" ? messages.participationModeImplicit : consequence.mode === "seller-owned" ? messages.participationModeSellerOwned : messages.participationModePlatform}
        </Badge>
      </div>

      {platformMode ? (
        <>
          <div className="grid gap-2 sm:grid-cols-[minmax(0,18rem)_minmax(0,1fr)] sm:items-end">
            <DeadlineField value={campaign.participation?.responseDeadline ?? ""} jalali={jalali} messages={messages} onChange={onDeadline} />
            <div className="flex flex-wrap items-center gap-2">
              <Badge tone="warning">{messages.participationSampleOnly}</Badge>
              <p className="text-[11px] text-muted">{messages.participationFixtureNote}</p>
            </div>
          </div>
          {deadlineIssues.length > 0 ? (
            <ul className="space-y-0.5" data-testid="participation-issues">
              {deadlineIssues.map((code) => <li key={code} className="text-xs text-danger">{messages[PARTICIPATION_ISSUE_KEYS[code]]}</li>)}
            </ul>
          ) : null}

          {consequence.candidatesPending ? <p className="text-[11px] text-warning" data-testid="participation-pending">{messages.participationPending}</p> : null}
          {consequence.candidateTotal !== undefined && consequence.candidateTotal > consequence.candidates.length ? (
            <p className="text-[11px] text-warning" data-testid="participation-truncated">
              {promotionPreviewText(messages.participationCandidatesTruncated, { shown: fmt.format(consequence.candidates.length), total: fmt.format(consequence.candidateTotal) })}
            </p>
          ) : null}

          <p className="text-[11px] text-muted tabular-nums" data-testid="participation-counts">
            {promotionPreviewText(messages.participationCountsLine, {
              accepted: fmt.format(counts.accepted),
              pending: fmt.format(counts.pending),
              declined: fmt.format(counts.declined),
              noResponse: fmt.format(counts.noResponse),
              changed: fmt.format(counts.changed),
            })}
          </p>
          <p className="text-[11px] text-muted" data-testid="participation-activation-summary">
            {consequence.excluded.length > 0
              ? promotionPreviewText(messages.participationActivationExcluded, { count: fmt.format(consequence.excluded.length) })
              : messages.participationActivationReady}
          </p>
          {consequence.issues.filter((issue) => !deadlineIssues.includes(issue)).length > 0 ? (
            <ul className="space-y-0.5" data-testid="participation-status-issues">
              {consequence.issues.filter((issue) => !deadlineIssues.includes(issue)).map((code) => (
                <li key={code} className="text-xs text-danger">{messages[PARTICIPATION_ISSUE_KEYS[code]]}</li>
              ))}
            </ul>
          ) : null}

          <div className="grid gap-1.5 sm:grid-cols-[minmax(0,16rem)_minmax(0,12rem)]" data-testid="participation-filters">
            <Field id="participation-search" label={messages.participationColName}>
              <Input value={search} data-testid="participation-search" placeholder={messages.participationSearchPlaceholder}
                onChange={(event) => { setSearch(event.target.value); setPage(1); }} />
            </Field>
            <Field id="participation-status-filter" label={messages.participationStatusFilter}>
              <Select value={statusFilter} data-testid="participation-status-filter"
                onChange={(event) => { setStatusFilter(event.target.value as CandidateStatus | "all"); setPage(1); }}>
                <option value="all">{messages.participationFilterAll}</option>
                {(Object.keys(STATUS_KEYS) as CandidateStatus[]).map((status) => (
                  <option key={status} value={status}>{messages[STATUS_KEYS[status]]}</option>
                ))}
              </Select>
            </Field>
          </div>

          <div className="min-w-0 overflow-x-auto">
            <table className="w-full min-w-[36rem] border-collapse text-[11px]">
              <thead>
                <tr className="text-muted">
                  <th className="px-1.5 py-1 text-start font-bold">{messages.participationColName}</th>
                  <th className="px-1.5 py-1 text-start font-bold">{messages.participationColRole}</th>
                  <th className="px-1.5 py-1 text-start font-bold">{messages.participationColStatus}</th>
                  <th className="px-1.5 py-1 text-start font-bold">{messages.participationColAction}</th>
                </tr>
              </thead>
              <tbody>
                {pageRows.map(({ candidate, status }) => (
                  <tr key={candidate.sellerId} className="border-t border-border align-top" data-testid={`participation-row-${candidate.sellerId}`}>
                    <td className="px-1.5 py-1.5 break-words font-bold text-foreground">
                      {candidateLabel(candidate, sellerNames, registry, messages)}
                    </td>
                    <td className="px-1.5 py-1.5 text-muted">
                      {candidate.roles.map((role) => messages[ROLE_KEYS[role]]).join(" · ")}
                    </td>
                    <td className="px-1.5 py-1.5"><Badge tone={statusTone(status)}>{messages[STATUS_KEYS[status]]}</Badge></td>
                    <td className="px-1.5 py-1.5">
                      <Button type="button" tone="secondary" className="min-h-8 px-2 text-[11px]"
                        data-testid={`participation-simulate-${candidate.sellerId}`} onClick={() => setSimulate(candidate)}>
                        {messages.participationSimulateAction}
                      </Button>
                    </td>
                  </tr>
                ))}
                {pageRows.length === 0 ? (
                  <tr><td colSpan={4} className="px-1.5 py-2 text-muted">{messages.participationNoCandidates}</td></tr>
                ) : null}
              </tbody>
            </table>
          </div>

          {pageRowsAll.length > PARTICIPATION_PAGE_SIZE ? (
            <div className="flex flex-wrap items-center justify-between gap-2 text-[11px]" data-testid="participation-pager">
              <span className="text-muted tabular-nums" data-testid="participation-page-status">
                {promotionPreviewText(messages.participationPageStatus, { page: fmt.format(safePage), pages: fmt.format(pageCount) })}
              </span>
              <div className="flex items-center gap-1.5">
                <Button type="button" tone="secondary" className="min-h-8 px-2 text-[11px]" disabled={safePage <= 1}
                  data-testid="participation-page-prev" onClick={() => setPage(Math.max(1, safePage - 1))}>{messages.participationPagePrev}</Button>
                <Button type="button" tone="secondary" className="min-h-8 px-2 text-[11px]" disabled={safePage >= pageCount}
                  data-testid="participation-page-next" onClick={() => setPage(Math.min(pageCount, safePage + 1))}>{messages.participationPageNext}</Button>
              </div>
            </div>
          ) : null}

          <MessageBox
            open={simulate !== null}
            title={messages.participationSimulateTitle}
            text={messages.participationSimulateNote}
            closeLabel={messages.participationClose}
            testId="participation-simulate-dialog"
            onClose={() => setSimulate(null)}
            actions={simulate ? (
              <>
                <Button type="button" tone="secondary" className="min-h-9 px-2 text-[11px]" data-testid="participation-simulate-pending"
                  onClick={() => setResponse(simulate.sellerId, "pending")}>{messages.participationResponsePending}</Button>
                <Button type="button" tone="ghost" className="min-h-9 px-2 text-[11px]" data-testid="participation-simulate-declined"
                  onClick={() => setResponse(simulate.sellerId, "declined")}>{messages.participationStatusRejected}</Button>
                <Button type="button" className="min-h-9 px-2 text-[11px]" data-testid="participation-simulate-accepted"
                  onClick={() => setResponse(simulate.sellerId, "accepted")}>{messages.participationStatusAccepted}</Button>
              </>
            ) : null}
          />
        </>
      ) : (
        <div className="space-y-1" data-testid="participation-implicit-status">
          <p className="text-xs text-muted">
            {consequence.mode === "seller-owned" ? messages.participationSellerOwnedStatus : messages.participationStoreStatus}
          </p>
          {consequence.mode === "seller-owned" && consequence.candidates[0] ? (
            <div className="flex flex-wrap items-center gap-2 text-[11px]">
              <Badge tone="success">{messages.participationStatusAccepted}</Badge>
              <span className="break-words text-muted">{candidateLabel(consequence.candidates[0], {}, registry, messages)}</span>
              <span className="text-muted">{consequence.candidates[0].roles.map((role) => messages[ROLE_KEYS[role]]).join(" · ")}</span>
            </div>
          ) : null}
        </div>
      )}
    </div>
  );
}

function DeadlineField({ value, jalali, messages, onChange }: {
  value: string;
  jalali: boolean;
  messages: Messages;
  onChange: (iso: string) => void;
}) {
  const date = dayjs(value);
  const valid = Boolean(value) && date.isValid();
  if (!jalali) {
    return (
      <Field id="participation-deadline" label={messages.participationDeadlineBeforeStart}>
        <Input type="datetime-local" dir="ltr" data-testid="participation-deadline"
          value={valid ? date.format("YYYY-MM-DDTHH:mm") : ""}
          onChange={(event) => {
            const next = dayjs(event.target.value);
            onChange(event.target.value && next.isValid() ? next.toISOString() : "");
          }} />
      </Field>
    );
  }
  return (
    <div className="min-w-0 space-y-1" data-testid="participation-deadline-fa">
      <span className="block text-sm font-medium">{messages.participationDeadlineBeforeStart}</span>
      <div className="grid min-w-0 grid-cols-[minmax(0,1fr)_minmax(0,6.5rem)] gap-2">
        <JalaliDatePicker value={valid ? value : undefined} locale="fa" ariaLabel={messages.participationDeadlineBeforeStart}
          onChange={(iso) => {
            if (!iso) { onChange(""); return; }
            const next = dayjs(iso).hour(valid ? date.hour() : 0).minute(valid ? date.minute() : 0).second(0).millisecond(0);
            onChange(next.isValid() ? next.toISOString() : "");
          }} />
        <Input type="time" dir="ltr" aria-label={`${messages.participationDeadlineBeforeStart} — HH:MM`} disabled={!valid}
          data-testid="participation-deadline-time"
          value={valid ? date.format("HH:mm") : ""}
          onChange={(event) => {
            const [hour, minute] = event.target.value.split(":").map(Number);
            if (valid && event.target.value && Number.isFinite(hour) && Number.isFinite(minute)) {
              onChange(date.hour(hour!).minute(minute!).second(0).millisecond(0).toISOString());
            }
          }} />
      </div>
    </div>
  );
}

/* ————————————————————— labels and helpers ————————————————————— */

function candidateLabel(candidate: PreviewParticipationCandidate, names: Record<string, string>, registry: ReturnType<typeof useRegistryLocale>, messages: Messages): string {
  const fetched = names[candidate.sellerId];
  if (fetched && fetched.trim()) return fetched;
  const labels = candidate.labels;
  if (labels) {
    // Candidate labels resolve through the active registry language; a lone id label is not a name.
    const localized = resolveRegistryFixtureLabel(labels, registry, "");
    const isIdFallback = Object.keys(labels).length === 1 && localized === candidate.sellerId;
    if (localized && !isIdFallback) return localized;
  }
  return messages.participationNameUnavailable;
}

function partnerReference(partnerId: string | null): PreviewPartnerReference | null {
  if (!partnerId) return null;
  return PREVIEW_PARTNER_REFERENCES.find((row) => row.id === partnerId) ?? null;
}

function partnerLabel(partnerId: string, registry: ReturnType<typeof useRegistryLocale>, messages: Messages): string {
  const reference = partnerReference(partnerId);
  if (!reference) return messages.fundingIssueUnknownParty;
  // Verified reference labels follow the active registry language, never a two-letter guess.
  return resolveRegistryFixtureLabel(reference.labels, registry, messages.fundingIssueUnknownParty);
}

function agreementLabel(agreement: PreviewPartnerReference["agreement"] | undefined, messages: Messages): string {
  if (agreement === "approved") return messages.agreementApproved;
  if (agreement === "pending") return messages.agreementPending;
  if (agreement === "expired") return messages.agreementExpired;
  if (agreement === "not-required") return messages.agreementNotRequired;
  return messages.agreementMissing;
}

function partyLabel(
  partyType: PreviewFundingPartyType,
  partyId: string | null,
  sellerOptions: ReadonlyArray<{ id: string; label: string }>,
  messages: Messages,
): string {
  if (partyType === "platform") return messages.fundingModePlatform;
  if (partyType === "seller") {
    const match = sellerOptions.find((option) => option.id === partyId);
    return match?.label ?? messages.fundingIssueUnknownParty;
  }
  return partyId ? messages.fundingModePartner : messages.fundingIssueUnknownParty;
}

function splitOf(plan: PreviewFundingPlanV2): PreviewFundingSplit {
  const split = { platformBps: 0, sellerBps: 0, partnerBps: 0 };
  for (const row of plan.allocations) {
    const bps = row.shareBps ?? 0;
    if (bps <= 0) continue;
    if (row.partyType === "platform") split.platformBps += bps;
    else if (row.partyType === "seller") split.sellerBps += bps;
    else split.partnerBps += bps;
  }
  return split;
}

function splitTextOf(split: PreviewFundingSplit | null, messages: Messages, percentText: (bps: number) => string): string {
  if (!split) return messages.fundingUnavailable;
  const parts: string[] = [];
  if (split.platformBps > 0) parts.push(`${messages.fundingModePlatform} ${percentText(split.platformBps)}`);
  if (split.sellerBps > 0) parts.push(`${messages.fundingModeSeller} ${percentText(split.sellerBps)}`);
  if (split.partnerBps > 0) parts.push(`${messages.fundingModePartner} ${percentText(split.partnerBps)}`);
  return parts.length ? parts.join(" · ") : messages.fundingIssueZero;
}

function benefitTitle(reward: PreviewReward, messages: Messages, culture: string): string {
  void culture;
  switch (reward.kind) {
    case "line-percentage":
    case "cart-percentage": return messages.familyPercentage;
    case "quantity-tier":
    case "spend-tier": return messages.familyTiered;
    case "line-fixed":
    case "cart-fixed": return messages.familyFixed;
    case "line-target-price":
    case "bundle-price": return messages.familySetPrice;
    case "gift-line": return reward.giftMode === "pack" ? messages.familyGiftBundle : reward.giftMode === "choice" ? messages.familyGiftChoice : messages.familyGiftProduct;
    case "shipping": return messages.familyShipping;
    case "deferred-credit": return messages.familyCashback;
    case "loyalty-points": return messages.familyLoyalty;
    default: return messages.dash;
  }
}

function benefitSummary(reward: PreviewReward, culture: string, messages: Messages): string {
  const percent = (bps: number) => new Intl.NumberFormat(culture, { style: "percent", maximumFractionDigits: 2 }).format(bps / 10_000);
  const count = (value: number) => new Intl.NumberFormat(culture).format(value);
  switch (reward.kind) {
    case "line-percentage":
    case "cart-percentage": return percent(reward.percentageBps);
    case "line-fixed":
    case "cart-fixed": return count(reward.amountMinor);
    case "line-target-price":
    case "bundle-price": return count(reward.priceMinor);
    case "quantity-tier":
    case "spend-tier": return count(reward.tiers.length);
    case "gift-line": return count(reward.design?.giftItems?.length ?? reward.components?.length ?? reward.choices?.length ?? reward.giftQty);
    case "shipping": return reward.mode === "free" ? messages.shipFreeOption : reward.mode === "percentage" ? percent(reward.percentageBps ?? 0) : count(reward.amountMinor ?? 0);
    case "deferred-credit": return reward.mode === "percentage" ? percent(reward.percentageBps ?? 0) : count(reward.amountMinor ?? 0);
    case "loyalty-points": return messages.fundingPointsNotValued;
    default: return "";
  }
}

function giftTitle(raw: string, registry: ReturnType<typeof useRegistryLocale>, messages: Messages): string {
  if (raw.startsWith("gift:") || raw.startsWith("pack:")) {
    const offerId = raw.slice(raw.indexOf(":") + 1);
    const offer = PREVIEW_OFFERS.find((row) => row.id === offerId);
    if (!offer) return messages.dash;
    return resolveRegistryFixtureLabel(offer.labels, registry, messages.dash);
  }
  return raw.trim() || messages.dash;
}

function giftStatusLabel(status: string, messages: Messages): string {
  if (status === "valued") return messages.giftValuationStatusValued;
  if (status === "pending-supplier") return messages.giftValuationStatusPendingSupplier;
  if (status === "invalid") return messages.giftValuationStatusInvalid;
  if (status === "ambiguous") return messages.giftValuationAmbiguous;
  return messages.giftValuationMissing;
}

function giftStatusTone(status: string): "success" | "warning" | "danger" {
  if (status === "valued") return "success";
  if (status === "pending-supplier") return "warning";
  return "danger";
}

function statusTone(status: CandidateStatus): "success" | "warning" | "danger" | "neutral" {
  if (status === "accepted") return "success";
  if (status === "pending") return "warning";
  if (status === "changed") return "warning";
  return "danger";
}
