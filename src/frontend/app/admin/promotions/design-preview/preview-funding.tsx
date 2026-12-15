"use client";

/**
 * TOOBA-S11-A ITEM-SCOPE-REFACTOR — Participation & Funding tab (design only).
 * Derived seller participation (fixture-simulated responses), deadline and material-terms invalidation,
 * funding default + per-benefit exact-100% allocations, gift valuation authority and read-only budget summary.
 */

import { useMemo } from "react";
import { Badge, Button, Field, Input, Select } from "../../../../design-system";
import { useRegistryLocale } from "../../../../lib/i18n/locale-context.tsx";
import { resolveRegistryFixtureLabel } from "../../../../lib/i18n/registry-locale-model.ts";
import { promotionPreviewMessagesFor, promotionPreviewText } from "../../../../lib/i18n/promotion-preview-messages.ts";
import {
  PREVIEW_PARTNERS, previewBudgetAvailable, previewDefaultFinalLimits, previewFundingPlanFor,
  previewFundingPlanIssues, previewFundingSplitByPlan, previewFundingExampleCosts, previewResolveFundingPlan,
  type PreviewAgreementStatus, type PreviewEdition, type PreviewFundingAllocation, type PreviewFundingPlan,
} from "./preview-model-final-preview.ts";
import {
  previewGiftValuationAuthority, previewGiftValuationIssues,
  previewMaterialTermsFingerprint, previewParticipationConsequence, previewParticipationDeadlineIssues,
  type PreviewParticipationConsequence, type PreviewParticipationIssueCode, type PreviewParticipationRole, type PreviewSellerResponse,
} from "./preview-model-participation.ts";
import { useSellerDisplayNames } from "./preview-item-scope-resolution.ts";
import type { PreviewCampaign } from "./preview-model.ts";
import type { PreviewReward } from "./preview-model-rewards.ts";

type Messages = ReturnType<typeof promotionPreviewMessagesFor>;

const AGREEMENT_KEYS = {
  approved: "agreementApproved",
  pending: "agreementPending",
  missing: "agreementMissing",
  expired: "agreementExpired",
  "not-required": "agreementNotRequired",
} as const;

const ISSUE_KEYS = {
  "funding-total": "fundingInvalidTotal",
  "funding-negative": "fundingInvalidNegative",
  "funding-duplicate": "fundingInvalidDuplicate",
  "funding-zero": "fundingInvalidZero",
  "funding-agreement": "fundingGiftCostPending",
  "funding-identity": "fundingNoDebt",
} as const;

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

const RESPONSE_OPTIONS: ReadonlyArray<{ value: PreviewSellerResponse; key: keyof Messages }> = [
  { value: "pending", key: "participationResponsePending" },
  { value: "accepted", key: "participationAccepted" },
  { value: "declined", key: "participationDeclined" },
  { value: "no-response", key: "participationNoResponse" },
];

const defaultModeFor = (campaign: PreviewCampaign, edition: PreviewEdition): PreviewFundingPlan["mode"] =>
  edition === "marketplace-seller" || campaign.ownerSellerId ? "seller" : "platform";

function planForCampaign(campaign: PreviewCampaign, edition: PreviewEdition): PreviewFundingPlan {
  return campaign.fundingPlan ?? previewFundingPlanFor(defaultModeFor(campaign, edition), edition);
}

function money(minor: number, currency: string, culture: string): string {
  return `${new Intl.NumberFormat(culture).format(Math.round(minor))} ${currency}`;
}

function toLocalInput(iso?: string): string {
  if (!iso) return "";
  const date = new Date(iso);
  if (!Number.isFinite(date.getTime())) return "";
  const pad = (value: number) => String(value).padStart(2, "0");
  return `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())}T${pad(date.getHours())}:${pad(date.getMinutes())}`;
}

function fmtCount(value: number): string {
  return new Intl.NumberFormat().format(value);
}

function parseInteger(raw: string): number | null {
  const normalized = raw.replace(/[۰-۹]/g, (d) => String("۰۱۲۳۴۵۶۷۸۹".indexOf(d))).replace(/[٠-٩]/g, (d) => String("٠١٢٣٤٥٦٧٨٩".indexOf(d)));
  if (!/^\d*$/.test(normalized)) return null;
  const value = Number(normalized);
  return Number.isSafeInteger(value) ? value : null;
}

export function PreviewFunding({
  campaign, edition, currency, onPatch, onRewardChange, participation, materialFingerprint,
}: {
  campaign: PreviewCampaign;
  edition: PreviewEdition;
  currency: string;
  onPatch: (patch: Partial<PreviewCampaign>) => void;
  onRewardChange?: (rewardId: string, updater: (reward: PreviewReward) => PreviewReward) => void;
  participation?: PreviewParticipationConsequence;
  materialFingerprint?: string;
}) {
  const registry = useRegistryLocale();
  const m = promotionPreviewMessagesFor(registry.locale.culture);
  const plan = planForCampaign(campaign, edition);
  const overrides = campaign.benefitFunding ?? {};
  const limits = campaign.finalLimits ?? previewDefaultFinalLimits();
  const scopedModel = Array.isArray(campaign.rules);
  const benefits: PreviewReward[] = scopedModel
    ? (campaign.rules ?? []).flatMap((rule) => rule.rewards)
    : campaign.rewards;
  const examples = useMemo(() => previewFundingExampleCosts(), []);
  const shared = previewFundingPlanFor("shared", edition);
  const sharedBefore = previewFundingSplitByPlan(shared, examples.discount);
  const sharedAfter = previewFundingSplitByPlan(shared, examples.cappedDiscount);
  const consequence = participation ?? (Array.isArray(campaign.rules)
    ? previewParticipationConsequence(campaign, edition)
    : previewParticipationConsequence(campaign, edition, { sellerIds: [], pending: true }));
  const sellerNames = useSellerDisplayNames(consequence.candidates.map(candidate => candidate.sellerId));
  const deadlineIssues = previewParticipationDeadlineIssues(campaign, edition);
  const fingerprint = materialFingerprint ?? previewMaterialTermsFingerprint(campaign);
  const gifts = benefits.filter((reward) => reward.kind === "gift-line");

  const setPlan = (next: PreviewFundingPlan) => onPatch({ fundingPlan: next });
  const setOverride = (benefitId: string, next: PreviewFundingPlan | undefined) => {
    const map = { ...overrides };
    if (next) map[benefitId] = next; else delete map[benefitId];
    onPatch({ benefitFunding: map });
  };
  const setDeadline = (value: string) => {
    const next = value ? new Date(value).toISOString() : "";
    onPatch({ participation: { ...(campaign.participation ?? {}), responseDeadline: next } });
  };
  const setResponse = (sellerId: string, response: PreviewSellerResponse) => {
    const previous = campaign.participation ?? {};
    const responses = { ...(previous.responses ?? {}) };
    if (response === "pending") delete responses[sellerId];
    else responses[sellerId] = response === "accepted" ? { response, acceptedTermsFingerprint: fingerprint } : { response };
    onPatch({ participation: { ...previous, responses } });
  };
  const sellerLabel = (sellerId: string, labels?: Record<string, string>) =>
    sellerNames[sellerId] ?? resolveRegistryFixtureLabel(labels, registry, m.participationSellerFallback);

  return (
    <section className="space-y-3" data-testid="promotion-preview-funding">
      {/* ——— Participation ——— */}
      <div className="space-y-2 rounded-ds border border-border p-2" data-testid="promotion-preview-participation">
        <div className="flex flex-wrap items-center justify-between gap-2">
          <div>
            <h2 className="text-lg font-black text-foreground">{m.participationTitle}</h2>
            <p className="mt-1 max-w-3xl text-xs text-muted">{m.participationIntro}</p>
          </div>
          <Badge tone={consequence.mode === "platform" ? "info" : "neutral"}>
            {consequence.mode === "implicit-store" ? m.participationModeImplicit : consequence.mode === "seller-owned" ? m.participationModeSellerOwned : m.participationModePlatform}
          </Badge>
        </div>

        {consequence.mode === "platform" ? (
          <>
            <Field id="participation-deadline" label={m.participationDeadline} hint={m.participationTermsChangedHint}>
              <Input type="datetime-local" dir="ltr" data-testid="participation-deadline"
                value={toLocalInput(campaign.participation?.responseDeadline)}
                onChange={(event) => setDeadline(event.target.value)} />
            </Field>
            {deadlineIssues.length > 0 ? (
              <ul className="space-y-0.5" data-testid="participation-issues">
                {deadlineIssues.map((code) => <li key={code} className="text-xs text-danger">{m[PARTICIPATION_ISSUE_KEYS[code]]}</li>)}
              </ul>
            ) : null}
            <div className="space-y-1.5" data-testid="participation-candidates">
              <div className="flex flex-wrap items-center gap-2">
                <p className="text-xs font-bold text-foreground">{m.participationCandidates}</p>
                <Badge tone="warning">{m.participationFixtureNote}</Badge>
              </div>
              {consequence.candidates.length === 0 ? <p className="text-[11px] text-muted">{consequence.candidatesPending ? m.participationCandidatesUnavailable : m.participationNoCandidates}</p> : null}
              {consequence.candidatesPending ? <p className="text-[11px] text-warning" data-testid="participation-pending">{m.participationPending}</p> : null}
              {consequence.candidateTotal !== undefined && consequence.candidateTotal > consequence.candidates.length
                ? <p className="text-[11px] text-warning" data-testid="participation-truncated">{promotionPreviewText(m.participationCandidatesTruncated, { shown: fmtCount(consequence.candidates.length), total: fmtCount(consequence.candidateTotal) })}</p>
                : null}
              {consequence.candidates.map((candidate) => {
                const record = campaign.participation?.responses?.[candidate.sellerId];
                const response = record?.response ?? "pending";
                const changed = consequence.termsChanged.includes(candidate.sellerId);
                return (
                  <div key={candidate.sellerId} className="grid min-w-0 gap-1 rounded-lg border border-border p-1.5 sm:grid-cols-[1fr_12rem] sm:items-center" data-testid={`participation-candidate-${candidate.sellerId}`}>
                    <div className="min-w-0">
                      <p className="break-words text-xs font-bold text-foreground">{sellerLabel(candidate.sellerId, candidate.labels)}</p>
                      <p className="text-[11px] text-muted">{candidate.roles.map((role) => m[ROLE_KEYS[role]]).join(" · ")}</p>
                      {changed ? <p className="text-[11px] text-danger" data-testid={`participation-changed-${candidate.sellerId}`}>{m.participationTermsChanged}</p> : null}
                    </div>
                    <Field id={`participation-response-${candidate.sellerId}`} label={m.participationSimResponse}>
                      <Select value={response} data-testid={`participation-response-${candidate.sellerId}`}
                        onChange={(event) => setResponse(candidate.sellerId, event.target.value as PreviewSellerResponse)}>
                        {RESPONSE_OPTIONS.map((option) => <option key={option.value} value={option.value}>{m[option.key]}</option>)}
                      </Select>
                    </Field>
                  </div>
                );
              })}
            </div>
            <div className="grid gap-1.5 text-[11px] sm:grid-cols-2 lg:grid-cols-4" data-testid="participation-lists">
              <div className="rounded-lg bg-secondary/30 p-1.5" data-testid="participation-accepted">
                <p className="font-bold text-foreground">{m.participationAccepted}: {consequence.accepted.length}</p>
                <p className="break-words text-muted">{consequence.accepted.map((id) => sellerLabel(id)).join(" · ") || m.dash}</p>
              </div>
              <div className="rounded-lg bg-secondary/30 p-1.5" data-testid="participation-pending-list">
                <p className="font-bold text-foreground">{m.participationPendingList}: {consequence.pending.length}</p>
                <p className="break-words text-muted">{consequence.pending.map((id) => sellerLabel(id)).join(" · ") || m.dash}</p>
              </div>
              <div className="rounded-lg bg-secondary/30 p-1.5" data-testid="participation-declined">
                <p className="font-bold text-foreground">{m.participationDeclined} / {m.participationNoResponse}: {consequence.declined.length + consequence.noResponse.length}</p>
                <p className="break-words text-muted">{[...consequence.declined, ...consequence.noResponse].map((id) => sellerLabel(id)).join(" · ") || m.dash}</p>
              </div>
              <div className="rounded-lg bg-secondary/30 p-1.5" data-testid="participation-excluded">
                <p className="font-bold text-foreground">{m.participationExcluded}: {consequence.excluded.length}</p>
                <p className="break-words text-muted">{consequence.excluded.map((id) => sellerLabel(id)).join(" · ") || m.dash}</p>
              </div>
            </div>
            {consequence.issues.filter((issue) => issue !== "participation-deadline-missing" && issue !== "participation-deadline-invalid" && issue !== "participation-deadline-after-start").length > 0 ? (
              <ul className="space-y-0.5" data-testid="participation-status-issues">
                {consequence.issues.filter((issue) => !deadlineIssues.includes(issue)).map((code) => <li key={code} className="text-xs text-danger">{m[PARTICIPATION_ISSUE_KEYS[code]]}</li>)}
              </ul>
            ) : null}
            <p className="text-[10px] text-muted" data-testid="participation-terms-fingerprint">{m.participationTermsFingerprint}: <span dir="ltr">{fingerprint}</span></p>
          </>
        ) : (
          <p className="text-xs text-muted" data-testid="participation-implicit-status">
            {consequence.mode === "seller-owned" ? `${m.participationSellerOwnedStatus} (${consequence.candidates[0]?.sellerId ?? ""})` : m.participationStoreStatus}
          </p>
        )}
      </div>

      {/* ——— Funding ——— */}
      <div>
        <h2 className="text-lg font-black text-foreground">{m.fundingDefaultTitle}</h2>
        <p className="mt-1 max-w-3xl text-xs text-muted">{m.sampleNote} · {m.fundingNoDebt}</p>
      </div>

      <PlanEditor label={m.fundingDefaultTitle} plan={plan} edition={edition} currency={currency} messages={m} onChange={setPlan} testId="promotion-preview-funding-default" />

      <div className="rounded-ds border border-border p-2" data-testid="promotion-preview-funding-budget">
        <p className="text-[11px] font-bold text-foreground">{m.fundingBudgetSummary}</p>
        <p className="mt-1 text-[11px] text-muted">
          {m.limitsBudgetTitle}: {limits.budgetMode === "unlimited" ? m.limitsUnlimited : money(limits.budgetMinor ?? 0, currency, registry.locale.culture)} ·{" "}
          {m.limitsReserved}: {money(limits.reservedMinor, currency, registry.locale.culture)} ·{" "}
          {m.limitsConsumed}: {money(limits.consumedMinor, currency, registry.locale.culture)} ·{" "}
          {m.limitsAvailable}: {previewBudgetAvailable(limits) === null ? m.limitsUnlimited : money(previewBudgetAvailable(limits)!, currency, registry.locale.culture)}
        </p>
        <p className="mt-1 text-[11px] text-muted">{m.fundingReadOnlyBudget}</p>
      </div>

      <div className="space-y-2" data-testid="promotion-preview-funding-benefits">
        <p className="text-sm font-black text-foreground">{m.fundingPerBenefit}</p>
        <p className="text-[11px] text-muted" data-testid="funding-seller-role-note">{m.fundingSellerRoleNote}</p>
        {benefits.length === 0 ? <p className="text-[11px] text-muted">{m.issueNoBenefits}</p> : null}
        {benefits.map((reward) => (
          <BenefitFundingRow key={reward.id} reward={reward} plan={previewResolveFundingPlan(plan, overrides, reward.id)}
            isOverride={Boolean(overrides[reward.id])} edition={edition} currency={currency} messages={m}
            onOverride={() => setOverride(reward.id, plan)} onRestore={() => setOverride(reward.id, undefined)}
            onEdit={(next) => setOverride(reward.id, next)} />
        ))}
      </div>

      {/* ——— Gift valuation authority ——— */}
      <div className="space-y-2 rounded-ds border border-border p-2" data-testid="promotion-preview-gift-valuation">
        <div>
          <p className="text-sm font-black text-foreground">{m.giftValuationTitle}</p>
          <p className="mt-1 max-w-3xl text-[11px] text-muted">{m.giftValuationHint}</p>
        </div>
        {gifts.length === 0 ? <p className="text-[11px] text-muted">{m.giftValuationNone}</p> : null}
        {gifts.map((reward) => {
          const authority = previewGiftValuationAuthority(campaign, edition, reward);
          const issues = previewGiftValuationIssues(campaign, edition, reward);
          const value = reward.design?.giftValuationMinor;
          return (
            <div key={reward.id} className="space-y-1 rounded-lg bg-secondary/30 p-1.5" data-testid={`gift-valuation-${reward.id}`}>
              <div className="flex flex-wrap items-center gap-1.5">
                <span className="text-[11px] font-bold text-foreground">{reward.id}</span>
                <Badge tone={authority.authority === "marketplace" ? "info" : authority.authority === "supplier" ? "neutral" : "warning"}>
                  {m.giftValuationAuthority}: {authority.authority === "marketplace" ? m.giftValuationMarketplace : authority.authority === "supplier" ? m.giftValuationSupplier : m.giftValuationAmbiguous}
                </Badge>
                {authority.authority === "marketplace" ? <span className="text-[10px] text-muted">{authority.marketplaceShareBps / 100}%</span> : null}
              </div>
              {authority.authority === "marketplace" ? (
                <Field id={`gift-valuation-${reward.id}`} label={m.giftValuationInput}>
                  <Input type="text" inputMode="numeric" dir="ltr" data-testid={`gift-valuation-input-${reward.id}`}
                    value={value === undefined || value === null ? "" : String(value)} placeholder="0" disabled={!onRewardChange}
                    onChange={(event) => {
                      const parsed = parseInteger(event.target.value);
                      if (parsed !== null) onRewardChange?.(reward.id, (row) => ({ ...row, design: { ...row.design, giftValuationMinor: parsed } }));
                    }} />
                </Field>
              ) : authority.authority === "supplier" ? (
                <p className="text-[11px] text-muted" data-testid={`gift-valuation-supplier-${reward.id}`}>
                  {promotionPreviewText(m.giftValuationSupplierPending, { sellers: authority.supplierIds.join(" · ") || m.dash })}
                </p>
              ) : (
                <p className="text-[11px] text-warning" data-testid={`gift-valuation-ambiguous-${reward.id}`}>{m.giftValuationAmbiguousIssue}</p>
              )}
              {issues.length > 0 ? (
                <ul className="space-y-0.5" data-testid={`gift-valuation-issues-${reward.id}`}>
                  {issues.map((issue) => (
                    <li key={issue} className="text-[11px] text-danger">
                      {issue === "gift-valuation-missing" ? m.giftValuationMissing : issue === "gift-valuation-not-marketplace" ? m.giftValuationNotMarketplace : m.giftValuationAmbiguousIssue}
                    </li>
                  ))}
                </ul>
              ) : null}
            </div>
          );
        })}
      </div>

      <div className="rounded-lg border border-border p-2" data-testid="promotion-preview-funding-examples">
        <p className="text-[11px] font-bold text-foreground">{m.fundingExamples}</p>
        <p className="mt-1 text-[11px] text-muted">{m.fundingCostBasis} · {m.fundingCostAfterCaps}</p>
        <ul className="mt-1 space-y-0.5 text-[11px] text-muted">
          <li>{m.fundingModePlatform}: {m.agreementNotRequired} · 100%</li>
          <li>{m.fundingModeSeller}: {money(examples.discount, currency, registry.locale.culture)} → {money(examples.discount, currency, registry.locale.culture)}</li>
          <li>{m.fundingModePartner}: {m.fundingGiftCostPending}</li>
          <li>{m.fundingModeShared}: {money(examples.discount, currency, registry.locale.culture)} → {sharedBefore.map((row) => money(row.amountMinor, currency, registry.locale.culture)).join(" / ")}</li>
          <li>{m.fundingModeShared} + cap: {money(examples.cappedDiscount, currency, registry.locale.culture)} → {sharedAfter.map((row) => money(row.amountMinor, currency, registry.locale.culture)).join(" / ")}</li>
          <li>{m.fundingInvalidTotal}: 90% / 110%</li>
          <li>{m.agreementExpired}: {resolveRegistryFixtureLabel(PREVIEW_PARTNERS[1]!.labels, registry, PREVIEW_PARTNERS[1]!.id)}</li>
          <li>{m.fundingGiftCostPending}</li>
          <li>{m.fundingPointsNotMoney}</li>
        </ul>
        <p className="mt-1 text-[11px] text-warning">{m.fundingMultiPartnerPending}</p>
      </div>
    </section>
  );
}

function BenefitFundingRow({
  reward, plan, isOverride, edition, currency, messages, onOverride, onRestore, onEdit,
}: {
  reward: PreviewReward;
  plan: PreviewFundingPlan;
  isOverride: boolean;
  edition: PreviewEdition;
  currency: string;
  messages: Messages;
  onOverride: () => void;
  onRestore: () => void;
  onEdit: (next: PreviewFundingPlan) => void;
}) {
  const registry = useRegistryLocale();
  const validation = previewFundingPlanIssues(plan, edition);
  return (
    <div className="rounded-lg bg-secondary/30 p-1.5" data-testid={`promotion-preview-funding-benefit-${reward.id}`}>
      <div className="flex flex-wrap items-center gap-1.5">
        <span className="text-[11px] font-bold text-foreground">{reward.id}</span>
        <Badge tone={isOverride ? "info" : "neutral"}>{isOverride ? messages.fundingOverride : messages.fundingInherited}</Badge>
        <Badge tone={validation.issues.length ? "danger" : "success"}>{promotionPreviewText(messages.fundingTotalExact, {})} {validation.totalBps / 100}%</Badge>
        <span className="text-[10px] text-muted">
          {plan.allocations.map((row) => `${messages.fundingPartyType} ${row.partyType}: ${row.shareBps / 100}%`).join(" · ")}
        </span>
        <span className="ms-auto flex gap-1">
          {isOverride ? <Button type="button" tone="ghost" className="px-2 text-[10px]" data-testid={`promotion-preview-funding-restore-${reward.id}`} onClick={onRestore}>{messages.fundingRestore}</Button> : <Button type="button" tone="ghost" className="px-2 text-[10px]" data-testid={`promotion-preview-funding-override-${reward.id}`} onClick={onOverride}>{messages.fundingOverride}</Button>}
        </span>
      </div>
      {isOverride ? <PlanEditor label={messages.fundingOverride} plan={plan} edition={edition} currency={currency} messages={messages} onChange={onEdit} testId={`promotion-preview-funding-editor-${reward.id}`} compact /> : null}
    </div>
  );
}

function PlanEditor({
  label, plan, edition, currency, messages, onChange, testId, compact = false,
}: {
  label: string;
  plan: PreviewFundingPlan;
  edition: PreviewEdition;
  currency: string;
  messages: Messages;
  onChange: (plan: PreviewFundingPlan) => void;
  testId: string;
  compact?: boolean;
}) {
  const registry = useRegistryLocale();
  const validation = previewFundingPlanIssues(plan, edition);
  const modeOptions: Array<{ mode: PreviewFundingPlan["mode"]; label: string }> = [
    { mode: "platform", label: messages.fundingModePlatform },
    ...(edition === "single-store" ? [] : [{ mode: "seller" as const, label: messages.fundingModeSeller }]),
    { mode: "partner", label: messages.fundingModePartner },
    { mode: "shared", label: messages.fundingModeShared },
  ];
  const setMode = (mode: PreviewFundingPlan["mode"]) => onChange(previewFundingPlanFor(mode, edition));
  const updateRow = (id: string, patch: Partial<PreviewFundingAllocation>) =>
    onChange({ ...plan, allocations: plan.allocations.map((row) => row.id === id ? { ...row, ...patch } : row) });
  const addRow = () => onChange({
    ...plan,
    allocations: [...plan.allocations, {
      id: `a-${plan.allocations.length + 1}-${registry.locale.languageId ?? "new"}`.slice(0, 40),
      partyType: "partner", partyId: PREVIEW_PARTNERS[0]!.id, shareBps: 0, agreement: "approved",
    }],
  });
  return (
    <div className="space-y-1.5 rounded-lg border border-border p-2" data-testid={testId}>
      <div className="flex flex-wrap items-center justify-between gap-1">
        <p className="text-[11px] font-bold text-foreground">{label}</p>
        <Badge tone="info">{edition === "single-store" ? messages.fundingEditionSingle : messages.fundingEditionMarket} · {currency}</Badge>
      </div>
      <Field id={`${testId}-mode`} label={messages.fundingPartyType}>
        <Select value={plan.mode} data-testid={`${testId}-mode`} onChange={(event) => setMode(event.target.value as PreviewFundingPlan["mode"])}>
          {modeOptions.map((option) => <option key={option.mode} value={option.mode}>{option.label}</option>)}
        </Select>
      </Field>
      <div className="space-y-1">
        {plan.allocations.map((row) => {
          const partner = PREVIEW_PARTNERS.find((item) => item.id === row.partyId);
          return (
            <div key={row.id} className="grid gap-1 rounded-lg border border-border p-1.5 sm:grid-cols-5" data-testid={`${testId}-row-${row.id}`}>
              <Field id={`${row.id}-type`} label={messages.fundingPartyType}>
                <Select value={row.partyType} onChange={(event) => updateRow(row.id, { partyType: event.target.value as PreviewFundingAllocation["partyType"], partyId: event.target.value === "partner" ? PREVIEW_PARTNERS[0]!.id : row.partyId })}>
                  <option value="platform">{messages.fundingModePlatform}</option>
                  {edition !== "single-store" ? <option value="seller">{messages.fundingModeSeller}</option> : null}
                  <option value="partner">{messages.fundingModePartner}</option>
                </Select>
              </Field>
              <Field id={`${row.id}-party`} label={messages.fundingPartyIdentity}>
                {row.partyType === "partner" ? (
                  <Select value={row.partyId ?? ""} data-testid={`${testId}-row-${row.id}-party`} onChange={(event) => {
                    const next = PREVIEW_PARTNERS.find((item) => item.id === event.target.value);
                    updateRow(row.id, { partyId: event.target.value, agreement: next?.agreement ?? "missing" });
                  }}>
                    {PREVIEW_PARTNERS.map((item) => <option key={item.id} value={item.id}>{resolveRegistryFixtureLabel(item.labels, registry, item.id)}</option>)}
                  </Select>
                ) : row.partyType === "seller" ? (
                  <Input value={row.partyId ?? ""} dir="ltr" onChange={(event) => updateRow(row.id, { partyId: event.target.value })} />
                ) : (
                  <Input value={row.partyId ?? (edition === "single-store" ? "store" : "platform")} dir="ltr" onChange={(event) => updateRow(row.id, { partyId: event.target.value })} />
                )}
              </Field>
              <Field id={`${row.id}-share`} label={messages.fundingShare}>
                <Input type="number" inputMode="decimal" min={0} max={100} step={1} dir="ltr" data-testid={`${testId}-row-${row.id}-share`} value={String(row.shareBps / 100)}
                  onChange={(event) => updateRow(row.id, { shareBps: Math.round((Number(event.target.value) || 0) * 100) })} />
              </Field>
              <Field id={`${row.id}-agreement`} label={messages.fundingAgreement}>
                <Select value={row.agreement} data-testid={`${testId}-row-${row.id}-agreement`} onChange={(event) => updateRow(row.id, { agreement: event.target.value as PreviewAgreementStatus })}>
                  {(Object.keys(AGREEMENT_KEYS) as Array<keyof typeof AGREEMENT_KEYS>).map((status) => <option key={status} value={status}>{messages[AGREEMENT_KEYS[status]]}</option>)}
                </Select>
              </Field>
              <div className="flex items-end">
                <Button type="button" tone="ghost" className="px-2 text-[11px] text-danger" data-testid={`${testId}-row-${row.id}-remove`} onClick={() => onChange({ ...plan, allocations: plan.allocations.filter((item) => item.id !== row.id) })}>{messages.remove}</Button>
              </div>
            </div>
          );
        })}
      </div>
      <div className="flex flex-wrap items-center gap-2">
        <Button type="button" tone="secondary" className="min-h-8 px-2 text-[11px]" data-testid={`${testId}-add`} onClick={addRow}>{messages.fundingAddRow}</Button>
        <Badge tone={validation.issues.length ? "danger" : "success"}>{promotionPreviewText(messages.fundingTotalExact, {})} {validation.totalBps / 100}%</Badge>
        {validation.issues.length > 0 ? <span className="text-[11px] text-danger">{validation.issues.map((issue) => messages[ISSUE_KEYS[issue]]).join(" · ")}</span> : null}
      </div>
      {!compact ? <p className="text-[11px] text-muted">{messages.fundingNoNormalize} · {messages.fundingCostAfterCaps}</p> : null}
    </div>
  );
}
