"use client";

/**
 * TOOBA-S11-A FINAL UI PREVIEW — Funding tab (design only).
 * Campaign default + per-benefit inheritance/override, multi-party exact-100% allocations,
 * agreement states, read-only budget summary and illustrative funding examples.
 */

import { useMemo } from "react";
import { Badge, Button, Field, Input, Select } from "../../../../design-system";
import { useRegistryLocale } from "../../../../lib/i18n/locale-context.tsx";
import { promotionPreviewMessagesFor, promotionPreviewText } from "../../../../lib/i18n/promotion-preview-messages.ts";
import {
  PREVIEW_PARTNERS, previewBudgetAvailable, previewDefaultFinalLimits, previewFundingPlanFor,
  previewFundingPlanIssues, previewFundingSplitByPlan, previewFundingExampleCosts, previewResolveFundingPlan,
  type PreviewAgreementStatus, type PreviewEdition, type PreviewFundingAllocation, type PreviewFundingPlan,
} from "./preview-model-final-preview.ts";
import { previewCampaignRules, type PreviewCampaign } from "./preview-model.ts";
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

const defaultModeFor = (campaign: PreviewCampaign, edition: PreviewEdition): PreviewFundingPlan["mode"] =>
  edition === "marketplace-seller" || campaign.ownerSellerId ? "seller" : "platform";

const sellerIdFor = (campaign: PreviewCampaign, edition: PreviewEdition): string | null =>
  edition === "marketplace-seller" ? "seller-1" : campaign.ownerSellerId ?? "seller-1";

function planForCampaign(campaign: PreviewCampaign, edition: PreviewEdition): PreviewFundingPlan {
  return campaign.fundingPlan ?? previewFundingPlanFor(defaultModeFor(campaign, edition), edition);
}

function money(minor: number, currency: string, culture: string): string {
  return `${new Intl.NumberFormat(culture).format(Math.round(minor))} ${currency}`;
}

export function PreviewFunding({
  campaign, edition, currency, onPatch,
}: {
  campaign: PreviewCampaign;
  edition: PreviewEdition;
  currency: string;
  onPatch: (patch: Partial<PreviewCampaign>) => void;
}) {
  const registry = useRegistryLocale();
  const m = promotionPreviewMessagesFor(registry.locale.culture);
  const plan = planForCampaign(campaign, edition);
  const overrides = campaign.benefitFunding ?? {};
  const limits = campaign.finalLimits ?? previewDefaultFinalLimits();
  const rules = previewCampaignRules(campaign);
  const examples = useMemo(() => previewFundingExampleCosts(), []);
  const shared = previewFundingPlanFor("shared", edition);
  const sharedBefore = previewFundingSplitByPlan(shared, examples.discount);
  const sharedAfter = previewFundingSplitByPlan(shared, examples.cappedDiscount);

  const setPlan = (next: PreviewFundingPlan) => onPatch({ fundingPlan: next });
  const setOverride = (benefitId: string, next: PreviewFundingPlan | undefined) => {
    const map = { ...overrides };
    if (next) map[benefitId] = next; else delete map[benefitId];
    onPatch({ benefitFunding: map });
  };

  return (
    <section className="space-y-3" data-testid="promotion-preview-funding">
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
        {rules.every((rule) => rule.rewards.length === 0) ? <p className="text-[11px] text-muted">{m.issueNoBenefits}</p> : null}
        {rules.map((rule) => (
          <div key={rule.id} className="space-y-1.5 rounded-lg border border-border p-2" data-testid={`promotion-preview-funding-rule-${rule.id}`}>
            <p className="text-[11px] font-bold text-foreground">{rule.id}</p>
            {rule.rewards.map((reward) => (
              <BenefitFundingRow key={reward.id} reward={reward} plan={previewResolveFundingPlan(plan, overrides, reward.id)}
                isOverride={Boolean(overrides[reward.id])} edition={edition} currency={currency} messages={m}
                onOverride={() => setOverride(reward.id, plan)} onRestore={() => setOverride(reward.id, undefined)}
                onEdit={(next) => setOverride(reward.id, next)} />
            ))}
          </div>
        ))}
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
          <li>{m.agreementExpired}: {PREVIEW_PARTNERS[1]!.labels["lang-fa"]}</li>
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
        {plan.allocations.map((row) => (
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
                  const partner = PREVIEW_PARTNERS.find((item) => item.id === event.target.value);
                  updateRow(row.id, { partyId: event.target.value, agreement: partner?.agreement ?? "missing" });
                }}>
                  {PREVIEW_PARTNERS.map((partner) => <option key={partner.id} value={partner.id}>{partner.labels[registry.locale.culture.toLowerCase().startsWith("fa") ? "lang-fa" : "lang-en"] ?? partner.id}</option>)}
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
        ))}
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
