"use client";

import { useState } from "react";
import { Badge, Button, Field, Input, MessageBox, Select } from "../../../../design-system";
import { useRegistryLocale } from "../../../../lib/i18n/locale-context.tsx";
import { promotionPreviewText } from "../../../../lib/i18n/promotion-preview-messages.ts";
import { PREVIEW_PARTNER_REFERENCES, previewEffectiveFunding, previewFundingAllocationId, previewFundingAllowedModes, previewFundingModeParty, previewNewFundingPlanV2, previewParseShareBps, previewFundingSplitOfPlan, previewValidateFundingPlan, type PreviewFundingAllocationV2, type PreviewFundingContext, type PreviewFundingIssueCode, type PreviewFundingPlanV2, type PreviewFundingPartyType, type PreviewFundingMode } from "./preview-funding-model.ts";
import type { PreviewCampaign } from "./preview-model.ts";
import type { PreviewReward } from "./preview-model-rewards.ts";
import { ISSUE_KEYS, MODE_KEYS, partnerReference, partnerLabel, agreementLabel, partyLabel, splitTextOf, benefitTitle, benefitSummary } from "./preview-funding-labels.ts";
import type { Messages } from "./preview-funding-labels.ts";

/* ————————————————————— plan editor ————————————————————— */

export function PlanEditor({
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

export function BenefitFundingTable({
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
    ? (previewValidateFundingPlan(campaignPlan, context).ok ? previewFundingSplitOfPlan(campaignPlan) : null)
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
