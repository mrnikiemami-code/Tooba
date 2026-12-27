"use client";

import { useMemo, useState } from "react";
import { Trash2 } from "lucide-react";
import { Badge, Button, Dialog, Field, Input, MessageBox, SearchableSelect, Select } from "../../../design-system";
import { localizeDigits, moneyLocaleDigits, toAsciiNumberDigits } from "../../../lib/i18n/money-input.ts";
import { useRegistryLocale } from "../../../lib/i18n/locale-context.tsx";
import { partnerReferenceMessagesFor } from "../../../lib/i18n/partner-reference-messages.ts";
import { promotionPreviewText } from "../../../lib/i18n/promotion-preview-messages.ts";
import { previewEffectiveFunding, previewFundingAllocationId, previewFundingAllowedModes, previewFundingModeParty, previewNewFundingPlanV2, previewParseShareBps, previewFundingPartnerBreakdown, previewFundingSplitOfPlan, previewPartnerIdsExcept, previewSelectablePartners, previewValidateFundingPlan, type PreviewFundingAllocationV2, type PreviewFundingContext, type PreviewFundingIssueCode, type PreviewFundingPlanV2, type PreviewFundingPartyType, type PreviewFundingMode } from "./preview-funding-model.ts";
import { operationalLane, usePromotionPartnerRuntime } from "./partner-runtime-context.tsx";
import { PartnerSearchSelect } from "../components/partner-search-select.tsx";
import type { PreviewCampaign } from "./preview-model.ts";
import type { PreviewReward } from "./preview-model-rewards.ts";
import { ISSUE_KEYS, MODE_KEYS, PARTY_LABEL_KEYS, partnerLabel, partyLabel, splitTextWithPartners, benefitTitle, benefitSummary } from "./preview-funding-labels.ts";
import { usePartnerDisplayNames } from "./preview-item-scope-resolution.ts";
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
  onCreate: (mode: PreviewFundingMode, preserve?: readonly PreviewFundingAllocationV2[]) => void;
  onChange: (plan: PreviewFundingPlanV2) => void;
  onSerial: (serial: number) => void;
  compact?: boolean;
}) {
  const registry = useRegistryLocale();
  // Operational mode is an explicit catalog signal, not a transport-readiness probe: while the server
  // transport is still loading or disconnected the picker must fail closed and never fall back to the
  // sample directory. Only the design preview (non-operational) may offer sample partners.
  const partnerRuntime = usePromotionPartnerRuntime();
  const operational = partnerRuntime.kind === "operational";
  const lane = operationalLane(partnerRuntime);
  const partnerCopy = partnerReferenceMessagesFor(registry.locale.culture);
  const serverPartnerRequest = partnerRuntime.kind === "operational" ? partnerRuntime.request : null;
  const [pendingMode, setPendingMode] = useState<PreviewFundingMode | null>(null);

  // Switching into a mode clears prior shares, but the explicit mode change carries the current
  // allocations as `preserve`: single→shared keeps identity and entered share instead of resetting.
  const requestMode = (next: PreviewFundingMode) => {
    if (next === mode) return;
    if (!plan || plan.allocations.every((row) => row.shareRaw === null && row.shareBps === null)) { onCreate(next, plan?.allocations); return; }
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
  const hasPlatformRow = (plan?.allocations ?? []).some((row) => row.partyType === "platform");
  const hasSellerRow = (plan?.allocations ?? []).some((row) => row.partyType === "seller");
  // Platform/store and the derived selling-seller are single dimensions; partners are not capped.
  const addPartner = () => {
    if (!plan) return;
    onChange({
      ...plan,
      allocations: [...plan.allocations, { id: previewFundingAllocationId(serial, "partner"), partyType: "partner", partyId: null, shareBps: null, shareRaw: null }],
    });
    onSerial(serial + 1);
  };
  const addPlatform = () => {
    if (!plan || hasPlatformRow) return;
    const partyId = context.edition === "single-store" ? context.storePartyId ?? "store" : "platform";
    onChange({ ...plan, allocations: [...plan.allocations, { id: previewFundingAllocationId(serial, "platform"), partyType: "platform", partyId, shareBps: null, shareRaw: null }] });
    onSerial(serial + 1);
  };
  const addSeller = () => {
    if (!plan || hasSellerRow || !roleAllowed("seller")) return;
    onChange({ ...plan, allocations: [...plan.allocations, { id: previewFundingAllocationId(serial, "seller"), partyType: "seller", partyId: context.ownerSellerId ?? null, shareBps: null, shareRaw: null }] });
    onSerial(serial + 1);
  };

  const derived = previewFundingModeParty(mode, context);
  const singleParty = mode !== "shared" && mode !== "partner";
  const sellerPicker = mode === "seller" && !context.ownerSellerId;
  // Partner ids already used by another row are filtered out of this row's picker; a row keeps its
  // own current selection so an older draft value is preserved (a now-invalid one shows an error).
  const partnerIdsExcept = (rowId: string): Set<string> => previewPartnerIdsExcept(plan?.allocations ?? [], rowId);

  return (
    <div className="min-w-0 space-y-2 rounded-ds border border-border p-2" data-testid={testId}>
      <Field id={`${testId}-mode`} label={messages.fundingMethodLabel}>
        <Select value={mode} data-testid={`${testId}-mode`} onChange={(event) => requestMode(event.target.value as PreviewFundingMode)}>
          {allowedModes.map((option) => <option key={option} value={option}>{messages[MODE_KEYS[option]]}</option>)}
        </Select>
      </Field>

      {/* Sample-directory notice belongs to the design preview only; the operational path never
          surfaces sample partners, even while the server transport is loading or unreachable. */}
      {!operational && plan?.allocations.some(row => row.partyType === "partner") ? <p className="text-xs text-muted">{messages.fundingPartnerSampleNote}</p> : null}

      {singleParty && derived && !sellerPicker ? (
        <div className="flex flex-wrap items-center gap-2 rounded-lg bg-secondary/30 p-2" data-testid={`${testId}-derived`}>
          <span className="break-all text-xs font-bold text-foreground">
            {partyLabel(derived.partyType, derived.partyId, sellerOptions, messages)}
          </span>
          <Badge tone="neutral">{percentText(10_000)}</Badge>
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

      {!singleParty && plan ? (
        <div className="min-w-0">
          <table className="w-full table-fixed border-collapse text-xs">
            <colgroup><col className="w-[20%]" /><col className="w-[36%]" /><col className="w-[36%]" /><col className="w-[8%]" /></colgroup>
            <thead>
              <tr className="text-muted">
                <th className="px-1.5 py-1 text-start font-bold">{messages.fundingColPayer}</th>
                <th className="px-1.5 py-1 text-start font-bold">{messages.fundingColName}</th>
                <th className="px-1.5 py-1 text-start font-bold">{messages.fundingShareField}</th>
                <th className="px-1.5 py-1 text-start font-bold">{messages.fundingColActions}</th>
              </tr>
            </thead>
            <tbody>
              {plan.allocations.map((row) => {
                const issue = rowIssues(row);
                const usedByOthers = partnerIdsExcept(row.id);
                return (
                  <tr key={row.id} className="border-t border-border align-top" data-testid={`${testId}-row-${row.id}`}>
                    <td className="px-1.5 py-1.5">
                      {/* Party type is a plain readable payer label, never an editable redundant
                          dropdown or provider/identity vocabulary. */}
                      <span className="break-words font-bold text-foreground" data-testid={`${testId}-row-${row.id}-role`}>
                        {messages[PARTY_LABEL_KEYS[row.partyType]]}
                      </span>
                    </td>
                    <td className="px-1.5 py-1.5">
                      {row.partyType === "partner" ? (
                        operational ? (
                          lane === "admin" && serverPartnerRequest ? (
                            <PartnerSearchSelect request={serverPartnerRequest} value={row.partyId ?? ""}
                              culture={registry.locale.culture} label={messages.fundingColName}
                              excludeIds={usedByOthers}
                              testId={`${testId}-row-${row.id}-party`}
                              onChange={id => updateRow(row.id, { partyId: id || null })} />
                          ) : (
                            // Operational transport still loading, unreachable, or a seller lane with no
                            // partner registry surface: fail closed with a disabled picker and localized
                            // copy — never leak sample partners or call an admin-only partner route.
                            <SearchableSelect value="" label={messages.fundingColName}
                              placeholder={partnerCopy.partnerUnavailable} searchLabel={messages.fundingPartnerSearch}
                              emptyLabel={partnerCopy.partnerUnavailable} disabled fitViewport
                              testId={`${testId}-row-${row.id}-party`} options={[]} onChange={() => {}} />
                          )
                        ) : (
                          <SearchableSelect value={row.partyId ?? ""} label={messages.fundingColName}
                            placeholder={messages.fundingPartnerPick} searchLabel={messages.fundingPartnerSearch}
                            emptyLabel={messages.fundingPartnerEmpty} fitViewport
                            testId={`${testId}-row-${row.id}-party`}
                            options={previewSelectablePartners()
                              .filter(item => item.id === row.partyId || !usedByOthers.has(item.id))
                              .map(item => ({ value: item.id, label: partnerLabel(item.id, registry, messages, undefined, false) }))}
                            selectedLabel={row.partyId ? partnerLabel(row.partyId, registry, messages, undefined, false) : undefined}
                            onChange={id => updateRow(row.id, { partyId: id || null })} />
                        )
                      ) : row.partyType === "seller" ? (
                        <span className="break-words text-foreground">
                          {context.ownerSellerId ? partyLabel("seller", context.ownerSellerId, sellerOptions, messages) : messages.fundingSellerDerived}
                        </span>
                      ) : (
                        <span className="break-all text-foreground">
                          {partyLabel("platform", row.partyId, sellerOptions, messages)}
                        </span>
                      )}
                    </td>
                    <td className="px-1.5 py-1.5">
                      <Input type="text" inputMode="decimal" dir="ltr" className="!h-11 !min-h-11 !w-full !text-center tabular-nums"
                        aria-label={messages.fundingShareField} aria-invalid={Boolean(issue) || undefined}
                        data-testid={`${testId}-row-${row.id}-share`}
                        value={localizeDigits(row.shareRaw ?? (row.shareBps === null ? "" : String(row.shareBps / 100)), culture).replace(".", moneyLocaleDigits(culture).decimal)}
                        onChange={(event) => {
                          const raw = toAsciiNumberDigits(event.target.value).replace(moneyLocaleDigits(culture).decimal, ".");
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
                      <Button type="button" tone="ghost" className="!h-11 !min-h-11 !w-9 !p-0 text-muted hover:!text-danger"
                        aria-label={messages.remove} title={messages.remove}
                        data-testid={`${testId}-row-${row.id}-remove`} onClick={() => removeRow(row.id)}><Trash2 className="h-4 w-4" aria-hidden="true" /></Button>
                    </td>
                  </tr>
                );
              })}
            </tbody>
          </table>
        </div>
      ) : null}

      {!singleParty && plan ? (
        <div className="flex flex-wrap items-center gap-2">
          <Button type="button" tone="secondary" className="min-h-9 px-2 text-[11px]"
            data-testid={`${testId}-add`} onClick={addPartner}>{messages.fundingAddPartner}</Button>
          {mode === "shared" && !hasPlatformRow && roleAllowed("platform") ? (
            <Button type="button" tone="ghost" className="min-h-9 px-2 text-[11px]"
              data-testid={`${testId}-add-platform`} onClick={addPlatform}>{messages.fundingAddPlatform}</Button>
          ) : null}
          {mode === "shared" && !hasSellerRow && roleAllowed("seller") ? (
            <Button type="button" tone="ghost" className="min-h-9 px-2 text-[11px]"
              data-testid={`${testId}-add-seller`} onClick={addSeller}>{messages.fundingAddSeller}</Button>
          ) : null}
        </div>
      ) : null}

      {validation ? (() => {
        // Quiet untouched form: no red messages until the author actually entered a share. Until
        // then show a neutral prompt; once touched, show exactly one total line plus at most one
        // actionable error (a row-level issue is already shown inline on its field).
        const touched = (plan?.allocations ?? []).some((row) => row.shareRaw !== null || row.shareBps !== null);
        const totalText = validation.ok
          ? messages.fundingTotalOk
          : validation.totalBps === 10_000
            ? promotionPreviewText(messages.fundingTotalCompletePending, { total: new Intl.NumberFormat(culture, { maximumFractionDigits: 2 }).format(100) })
            : promotionPreviewText(messages.fundingTotalStatus, { total: new Intl.NumberFormat(culture, { maximumFractionDigits: 2 }).format(validation.totalBps / 100) });
        const firstPlanIssue = planIssues[0]?.code ?? null;
        return (
          <div className="space-y-0.5" data-testid={`${testId}-total`}>
            <p className={validation.ok ? "text-[11px] font-bold text-success" : touched ? "text-[11px] font-bold text-danger" : "text-[11px] text-muted"}
              data-testid={`${testId}-total-status`}>
              {validation.ok ? totalText : touched ? totalText : messages.fundingTotalPrompt}
            </p>
            {touched && firstPlanIssue ? (
              <p className="text-[11px] text-danger" data-testid={`${testId}-total-issue`}>{messages[ISSUE_KEYS[firstPlanIssue]]}</p>
            ) : null}
          </div>
        );
      })() : (
        <p className="text-[11px] text-muted" data-testid={`${testId}-total-status`} />
      )}

      <MessageBox
        tone="warning"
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
              if (next) onCreate(next, plan?.allocations);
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
  const [editorPlan, setEditorPlan] = useState<PreviewFundingPlanV2 | null>(null);
  const registry = useRegistryLocale();
  const culture = registry.locale.culture;

  const campaignPlanValidation = campaignPlan ? previewValidateFundingPlan(campaignPlan, context) : null;
  const defaultSplit = campaignPlan && campaignPlanValidation?.ok ? previewFundingSplitOfPlan(campaignPlan) : null;
  const defaultPartners = campaignPlan && campaignPlanValidation?.ok ? (previewFundingPartnerBreakdown(campaignPlan)) : [];

  // Real registry code — name for every partner that appears in a default or effective breakdown;
  // the sample directory only backs the design preview, so a real GUID resolves from the server.
  const partnerNames = usePartnerDisplayNames(useMemo(() => benefits.flatMap((reward) => {
    const effective = previewEffectiveFunding(
      { fundingPlanV2: campaign.fundingPlanV2, benefitFundingV2: campaign.benefitFundingV2, benefitId: reward.id },
      context,
      reward.funding,
    );
    return effective.ok ? effective.partners.map((partner) => partner.partnerId) : [];
  }).concat(defaultPartners.map((partner) => partner.partnerId)), [benefits, campaign, context, defaultPartners]), culture);

  const setOverride = (benefitId: string, plan: PreviewFundingPlanV2 | undefined) => {
    const map = { ...overrides };
    if (plan) map[benefitId] = plan;
    else delete map[benefitId];
    onPatch({ benefitFundingV2: map });
  };

  return (
    <div className="min-w-0 space-y-2" data-testid="funding-benefits">
      <h2 className="text-lg font-black text-foreground">{messages.fundingBenefitSectionTitle}</h2>
      {benefits.length === 0 ? <p className="text-[11px] text-muted">{messages.fundingNoBenefits}</p> : null}
      {benefits.length > 0 ? (
        <div className="min-w-0 overflow-x-auto">
          <table className="w-full min-w-[40rem] border-collapse text-[11px]">
            <thead>
              <tr className="text-muted">
                <th className="px-1.5 py-1 text-start font-bold">{messages.fundingBenefitColumn}</th>
                <th className="px-1.5 py-1 text-start font-bold">{messages.fundingDefaultColumn}</th>
                <th className="px-1.5 py-1 text-start font-bold">{messages.fundingAppliedColumn}</th>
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
                  : !effective.ok ? messages.fundingIssueTotal
                    : splitTextWithPartners(effective.split, effective.partners, messages, percentText, (id) => partnerLabel(id, registry, messages, partnerNames, context.operationalPartners));
                return (
                  <tr key={reward.id} className="border-t border-border align-top" data-testid={`funding-benefit-${reward.id}`}>
                    <td className="px-1.5 py-1.5">
                      <p className="font-bold text-foreground">{benefitTitle(reward, messages, culture)}</p>
                      <p className="text-muted">{benefitSummary(reward, culture, messages)}</p>
                    </td>
                    <td className="px-1.5 py-1.5 text-muted">{defaultSplit ? splitTextWithPartners(defaultSplit, defaultPartners, messages, percentText, (id) => partnerLabel(id, registry, messages, partnerNames, context.operationalPartners)) : messages.fundingStatusInherited}</td>
                    <td className="px-1.5 py-1.5 break-words text-foreground">{effectiveText}</td>
                    <td className="px-1.5 py-1.5"><Badge tone={tone}>{status}</Badge></td>
                    <td className="px-1.5 py-1.5">
                      <span className="flex flex-wrap gap-1">
                        <Button type="button" tone="secondary" className="min-h-8 px-2 text-[11px]"
                          data-testid={`funding-benefit-${reward.id}-edit`} onClick={() => {
                            const initial = overrides[reward.id] ?? campaignPlan;
                            const draft = initial ? structuredClone(initial) : previewNewFundingPlanV2(campaignMode, context, serial);
                            setEditorSerial(initial ? serial : serial + draft.allocations.length);
                            setEditorPlan(draft);
                            setEditing(reward.id);
                          }}>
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

      {editing && editorPlan ? (() => {
        const reward = benefits.find(item => item.id === editing);
        if (!reward) return null;
        const validation = previewValidateFundingPlan(editorPlan, context);
        const close = () => { setEditing(null); setEditorPlan(null); };
        return (
          <Dialog open onClose={close} title={`${messages.fundingEditAction} — ${benefitTitle(reward, messages, culture)}`} size="lg">
            <div className="space-y-3">
              <PlanEditor
                plan={editorPlan}
                mode={editorPlan.mode}
                modeSource="override"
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
                onCreate={(mode, preserve) => {
                  const next = previewNewFundingPlanV2(mode, context, editorSerial, preserve);
                  setEditorSerial(editorSerial + next.allocations.length);
                  setEditorPlan(next);
                }}
                onChange={setEditorPlan}
                onSerial={setEditorSerial}
              />
              <div className="flex justify-end gap-2 border-t border-border pt-3">
                <Button type="button" tone="secondary" onClick={close}>{messages.fundingResetCancel}</Button>
                <Button type="button" disabled={!validation.ok} data-testid="funding-benefit-editor-save" onClick={() => {
                  onPatch({ benefitFundingV2: { ...overrides, [editing]: editorPlan }, fundingRowSerial: Math.max(serial, editorSerial) });
                  close();
                }}>{messages.fundingSaveAction}</Button>
              </div>
            </div>
          </Dialog>
        );
      })() : null}

      <MessageBox
        tone="warning"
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
                if (editing === id) { setEditing(null); setEditorPlan(null); }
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

