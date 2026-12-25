"use client";

/**
 * OWNER-TIERED-AND-GIFT-DESIGN — compact tier editor inside the existing benefit dialog.
 * New authoring uses tierVersion 2 (inclusive ranges, final/cumulative, one summary table, one expanded
 * editor). Legacy tier shapes stay read-only with an explicit repair path.
 */
import { useApprovedCatalog } from "./catalog-context.tsx";
import { useEffect, useMemo, useState } from "react";
import { AppGridSelectionDialog, Badge, Button, Field, Input, MessageBox, MoneyInput } from "../../../design-system";
import type { GridColumnDef } from "../../../design-system/data-grid/types";
import { legacyResourceLocaleForCulture } from "../../../lib/i18n/locale.ts";
import { useRegistryLocale } from "../../../lib/i18n/locale-context.tsx";
import { formatMoneyInput } from "../../../lib/i18n/money-input.ts";
import { promotionPreviewMessagesFor, promotionPreviewText } from "../../../lib/i18n/promotion-preview-messages.ts";
import { partnerReferenceMessagesFor } from "../../../lib/i18n/partner-reference-messages.ts";
import { catalogReferenceLabel } from "../components/catalog-reference-display.ts";
import type { PreviewReward } from "./preview-model-rewards.ts";
import { previewTierGiftKey, type PreviewTierBenefit, type PreviewTierRow } from "./preview-model-tiers.ts";
import {
  PREVIEW_TIER_V2_VERSION,
  previewNewTierV2,
  previewParseTierQuantityInput,
  previewRepairTierToV2,
  previewTierIsV2,
  previewTierLegacyUnsupported,
  previewTierQuantitySupport,
  previewTierV2Basis,
  previewTierV2Bounds,
  previewTierV2Components,
  previewTierV2Issues,
  previewTierV2Mode,
  previewTierV2Overlaps,
  previewTierV2QuantityPrecision,
  previewTierQuantityToScaled,
  type PreviewTierV2Basis,
  type PreviewTierV2Issue,
} from "./preview-tier-v2.ts";
import type { PreviewItemScope } from "./preview-model-item-scope.ts";
import type { ItemScopeResolutionState } from "./preview-item-scope-resolution.ts";
import { createGiftOfferSelectionAdapter, type PreviewGiftOfferCandidate } from "./preview-gift-offer-adapter.ts";
import { parsePreviewTierPercentageBps } from "./preview-numeric-input.ts";

type TierReward = Extract<PreviewReward, { kind: "quantity-tier" | "spend-tier" }>;
type GiftPickerRow = PreviewGiftOfferCandidate & { id: string };

function newTierId(rewardId: string): string {
  const unique = typeof crypto !== "undefined" && typeof crypto.randomUUID === "function"
    ? crypto.randomUUID().slice(0, 8)
    : `${Math.floor(Math.random() * 1e9)}`;
  return `${rewardId}-tier-${unique}`;
}

function QuantityBoundInput({
  id, label, value, culture, precision, decimalAllowed, invalidText, testId, onInvalidTextChange, onChange, messages,
}: {
  id: string;
  label: string;
  value: number | null;
  culture: string;
  precision: number;
  decimalAllowed: boolean;
  invalidText: string | null;
  testId: string;
  onInvalidTextChange: (text: string | null) => void;
  onChange: (value: number | null) => void;
  messages: ReturnType<typeof promotionPreviewMessagesFor>;
}) {
  const unsupportedValue = value !== null && previewTierQuantityToScaled(value, precision) === null;
  const effectiveInvalid = invalidText !== null || unsupportedValue;
  return (
    <Field id={id} label={label}>
      <MoneyInput value={value} culture={culture} decimalPlaces={decimalAllowed ? precision : 0}
        testId={testId} ariaLabel={label} placeholder={messages.dash} className="!text-center tabular-nums"
        invalidText={invalidText} onInvalidTextChange={onInvalidTextChange}
        onChange={(next, valid, canonical) => {
          if (!valid) return;
          const parsed = previewParseTierQuantityInput(canonical, precision);
          if (parsed.kind === "empty") { onInvalidTextChange(null); onChange(null); }
          else if (parsed.kind === "valid") { onInvalidTextChange(null); onChange(next); }
          else onInvalidTextChange(canonical);
        }} />
      {effectiveInvalid ? <p role="alert" className="mt-1 text-[11px] text-danger" data-testid={`${testId}-invalid`}>{messages.tierV2QuantityBoundsError}</p> : null}
    </Field>
  );
}

export function PreviewTierBenefitEditor({ reward, currencyLabel = "", currencyDecimals = 0, itemScope, scopeState, onChange, onInvalidChange }: {
  reward: TierReward;
  currencyLabel?: string;
  currencyDecimals?: number;
  itemScope?: PreviewItemScope;
  scopeState?: ItemScopeResolutionState;
  onChange: (reward: PreviewReward) => void;
  onInvalidChange?: (invalid: boolean) => void;
}) {
  const registry = useRegistryLocale();
  const culture = registry.locale.culture;
  const m = promotionPreviewMessagesFor(culture);
  const unavailableLabel = partnerReferenceMessagesFor(registry.locale.culture).contractReferenceUnavailable;
  const fmtInt = useMemo(() => new Intl.NumberFormat(culture, { useGrouping: false, maximumFractionDigits: 6 }), [culture]);
  const fmtQty = useMemo(() => new Intl.NumberFormat(culture, { useGrouping: true, maximumFractionDigits: 6 }), [culture]);
  const fmtPercent = useMemo(() => new Intl.NumberFormat(culture, { useGrouping: false, maximumFractionDigits: 2 }), [culture]);
  const { giftSelectionAdapter } = useApprovedCatalog();
  const giftAdapter = useMemo(() => createGiftOfferSelectionAdapter(giftSelectionAdapter), [giftSelectionAdapter]);
  const v2 = previewTierIsV2(reward);
  const basis: PreviewTierV2Basis = previewTierV2Basis(reward);
  const tiers = reward.tiers;

  const [expandedId, setExpandedId] = useState<string | null>(() => (previewTierIsV2(reward) ? reward.tiers[0]?.id ?? null : null));
  const [editOriginal, setEditOriginal] = useState<{ tierId: string; original: PreviewTierRow | null } | null>(() => {
    if (!previewTierIsV2(reward) || !reward.tiers[0]) return null;
    return { tierId: reward.tiers[0].id, original: structuredClone(reward.tiers[0]) };
  });
  const [localError, setLocalError] = useState<string | null>(null);
  const [basisConfirm, setBasisConfirm] = useState<PreviewTierV2Basis | null>(null);
  const [deleteConfirm, setDeleteConfirm] = useState<string | null>(null);
  const [legacyRepairConfirm, setLegacyRepairConfirm] = useState(false);
  const [giftModalOpen, setGiftModalOpen] = useState(false);
  const [invalidFields, setInvalidFields] = useState<Record<string, string>>({});
  const [legacyInfo, setLegacyInfo] = useState<string | null>(null);

  useEffect(() => {
    onInvalidChange?.(Object.keys(invalidFields).length > 0);
  }, [invalidFields, onInvalidChange]);

  const moneyText = (amountMinor: number | null | undefined) =>
    amountMinor === null || amountMinor === undefined ? m.dash : `${formatMoneyInput(String(amountMinor), culture)}${currencyLabel ? " " + currencyLabel : ""}`;
  const setFieldInvalid = (key: string, text: string | null) => setInvalidFields((previous) => {
    const next = { ...previous };
    if (text === null) delete next[key]; else next[key] = text;
    return next;
  });

  // ————————————————————— Legacy (non-v2) read-only + explicit repair —————————————————————
  if (!v2) {
    const unsupported = previewTierLegacyUnsupported(reward);
    const legacyBasisLabel = reward.kind === "quantity-tier" ? m.tierBasisQuantity : m.tierBasisAmount;
    return (
      <div className="space-y-3" data-testid="benefit-tier-editor">
        <div className="space-y-2 rounded-lg border border-warning/40 bg-warning/5 p-2 text-start" data-testid="tier-legacy-panel">
          <p role="note" className="text-xs text-warning">{m.tierLegacyNotice}</p>
          {unsupported ? <p className="text-xs text-warning" data-testid="tier-legacy-blocked">{m.tierLegacyBlocked}</p> : null}
          {!unsupported ? (
            <Button type="button" tone="secondary" className="min-h-9 px-2 text-xs" data-testid="tier-legacy-repair" onClick={() => setLegacyRepairConfirm(true)}>
              {m.tierLegacyRepair}
            </Button>
          ) : null}
          <div className="space-y-1 text-[11px] text-muted" data-testid="tier-legacy-summary">
            <p className="font-bold text-foreground">{legacyBasisLabel} · {reward.mode === "marginal" ? m.tierModeMarginal : m.tierModeAll}</p>
            {reward.tiers.map((tier) => {
              const bounds = previewTierV2Bounds(tier, basis);
              return <p key={tier.id}>{(bounds.from ?? m.dash) + " – " + (bounds.to ?? m.dash)}</p>;
            })}
          </div>
        </div>
        <MessageBox open={legacyRepairConfirm} title={m.tierLegacyRepair} text={m.tierLegacyNotice} testId="tier-legacy-repair-confirmation"
          onClose={() => setLegacyRepairConfirm(false)}
          actions={<>
            <Button type="button" tone="secondary" onClick={() => setLegacyRepairConfirm(false)}>{m.tierBasisSwitchCancel}</Button>
            <Button type="button" tone="primary" data-testid="tier-legacy-repair-confirm" onClick={() => {
              const repaired = previewRepairTierToV2(reward);
              setLegacyRepairConfirm(false);
              if (!repaired.ok) { setLegacyInfo(m.tierLegacyBlocked); return; }
              onChange(repaired.reward);
              setExpandedId(repaired.reward.tiers[0]?.id ?? null);
              setEditOriginal(repaired.reward.tiers[0] ? { tierId: repaired.reward.tiers[0].id, original: structuredClone(repaired.reward.tiers[0]) } : null);
            }}>{m.tierLegacyRepair}</Button>
          </>} />
        {legacyInfo ? <p role="status" className="text-xs text-warning">{legacyInfo}</p> : null}
      </div>
    );
  }

  // ————————————————————— New v2 compact editor —————————————————————
  const quantitySupport = previewTierQuantitySupport(itemScope, scopeState);
  const authoritativePrecision = quantitySupport.status === "authoritative" ? quantitySupport.precision : null;
  const editPrecision = authoritativePrecision ?? 0;
  const decimalAllowed = authoritativePrecision !== null && authoritativePrecision > 0;
  const validationPrecision = authoritativePrecision !== null
    ? Math.min(previewTierV2QuantityPrecision(reward), authoritativePrecision)
    : previewTierV2QuantityPrecision(reward);
  const patchTier = (tierId: string, updater: (tier: PreviewTierRow) => PreviewTierRow) => {
    const nextTiers = tiers.map((tier) => tier.id === tierId ? updater(tier) : tier);
    const design = { ...reward.design, tierVersion: PREVIEW_TIER_V2_VERSION };
    if (basis === "quantity" && authoritativePrecision !== null) design.quantityPrecision = authoritativePrecision;
    onChange({ ...reward, tiers: nextTiers, design } as PreviewReward);
  };
  const writeBounds = (tierId: string, side: "from" | "to", value: number | null) => patchTier(tierId, (tier) => basis === "quantity"
    ? { ...tier, [side === "from" ? "minQuantity" : "maxQuantity"]: value }
    : { ...tier, [side === "from" ? "minSubtotalMinor" : "maxSubtotalMinor"]: value });
  const writePercentage = (tierId: string, bps: number | null) => patchTier(tierId, (tier) => {
    const gifts = (tier.benefits ?? []).filter((benefit) => benefit.kind === "gift-pack");
    const fixed = (tier.benefits ?? []).find((benefit) => benefit.kind === "fixed") ?? null;
    const percentage = bps === null ? null : { ...(tier.benefits ?? []).find(b => b.kind === "percentage"), kind: "percentage" as const, percentageBps: bps, amountMinor: null, giftOfferId: null, giftQty: null };
    return { ...tier, benefits: [percentage, fixed, ...gifts].filter(Boolean) as PreviewTierBenefit[] };
  });
  const writeFixed = (tierId: string, amountMinor: number | null) => patchTier(tierId, (tier) => {
    const gifts = (tier.benefits ?? []).filter((benefit) => benefit.kind === "gift-pack");
    const percentage = (tier.benefits ?? []).find((benefit) => benefit.kind === "percentage") ?? null;
    const fixed = amountMinor === null ? null : { ...(tier.benefits ?? []).find(b => b.kind === "fixed"), kind: "fixed" as const, percentageBps: null, amountMinor, giftOfferId: null, giftQty: null };
    return { ...tier, benefits: [percentage, fixed, ...gifts].filter(Boolean) as PreviewTierBenefit[] };
  });
  const writeGiftQty = (tierId: string, offerId: string, qty: number | null) => patchTier(tierId, (tier) => ({
    ...tier,
    benefits: (tier.benefits ?? []).map((benefit) => benefit.kind === "gift-pack" && previewTierGiftKey(benefit) === offerId ? { ...benefit, giftQty: qty } : benefit),
  }));
  const removeGift = (tierId: string, offerId: string) => patchTier(tierId, (tier) => ({
    ...tier,
    benefits: (tier.benefits ?? []).filter((benefit) => !(benefit.kind === "gift-pack" && previewTierGiftKey(benefit) === offerId)),
  }));

  const startEdit = (tier: PreviewTierRow, original: PreviewTierRow | null) => {
    setLocalError(null);
    setExpandedId(tier.id);
    setEditOriginal({ tierId: tier.id, original: original ? structuredClone(original) : null });
  };
  const openTier = (tier: PreviewTierRow) => {
    if (expandedId === tier.id) return;
    // Switching keeps edits already applied to the reward draft; no incomplete edit is discarded.
    startEdit(tier, tier);
  };
  const addTier = () => {
    const id = newTierId(reward.id);
    const tier = previewNewTierV2(id);
    const design = { ...reward.design, tierVersion: PREVIEW_TIER_V2_VERSION };
    if (basis === "quantity" && authoritativePrecision !== null) design.quantityPrecision = authoritativePrecision;
    onChange({ ...reward, tiers: [...tiers, tier], design } as PreviewReward);
    startEdit(tier, null);
  };
  const cancelEdit = () => {
    if (!editOriginal) { setExpandedId(null); setLocalError(null); return; }
    const { tierId, original } = editOriginal;
    if (original === null) {
      onChange({ ...reward, tiers: tiers.filter((tier) => tier.id !== tierId) } as PreviewReward);
    } else {
      onChange({ ...reward, tiers: tiers.map((tier) => tier.id === tierId ? structuredClone(original) : tier) } as PreviewReward);
    }
    setExpandedId(null);
    setEditOriginal(null);
    setLocalError(null);
  };
  const tierIssueMessage = (issues: PreviewTierV2Issue[]): string | null => {
    if (issues.length === 0) return null;
    if (issues.includes("tier-v2-quantity-pending")) return m.tierV2QuantityPendingError;
    if (issues.includes("tier-v2-quantity-unavailable")) return m.tierV2QuantityUnavailableError;
    if (issues.includes("tier-v2-quantity-precision")) return m.tierV2QuantityBoundsError;
    if (issues.some((issue) => issue === "tier-v2-bounds" || issue === "tier-v2-overlap" || issue === "tier-v2-empty")) return m.tierV2BoundsError;
    if (issues.some((issue) => issue === "tier-v2-gift-pending" || issue === "tier-v2-gift-invalid")) return m.tierV2GiftPendingError;
    if (issues.includes("tier-v2-repeat-unsupported")) return m.tierV2RepeatError;
    return m.tierV2BenefitError;
  };
  const finishEdit = () => {
    if (!expandedId) return;
    const current = tiers.find((tier) => tier.id === expandedId);
    if (!current) { setExpandedId(null); setEditOriginal(null); return; }
    const issues = previewTierV2Issues({ ...reward, tiers: [current] } as TierReward, Boolean(giftSelectionAdapter && !giftSelectionAdapter.labelledFixture), quantitySupport);
    // Overlaps are checked against all tiers explicitly.
    const overlaps = tiers.some((other) => other.id !== current.id && previewTierV2Overlaps(current, other, basis, validationPrecision));
    const invalidKey = Object.keys(invalidFields).find((key) => key.includes(current.id));
    if (issues.length > 0 || overlaps || invalidKey) {
      const message = invalidKey ? (basis === "quantity" && /tier-(from|to)-/.test(invalidKey) ? m.tierV2QuantityBoundsError : m.moneyInvalidInput) : overlaps && !issues.includes("tier-v2-overlap") ? m.tierV2BoundsError : tierIssueMessage(issues);
      setLocalError(message);
      return;
    }
    if (basis === "quantity" && authoritativePrecision !== null) {
      onChange({
        ...reward,
        design: { ...reward.design, tierVersion: PREVIEW_TIER_V2_VERSION, quantityPrecision: authoritativePrecision },
      } as PreviewReward);
    }
    setLocalError(null);
    setExpandedId(null);
    setEditOriginal(null);
  };
  const confirmBasisSwitch = (next: PreviewTierV2Basis) => {
    const id = newTierId(reward.id);
    const tier = previewNewTierV2(id);
    const design = { ...reward.design, tierVersion: PREVIEW_TIER_V2_VERSION };
    if (next === "quantity" && authoritativePrecision !== null) design.quantityPrecision = authoritativePrecision;
    onChange({
      ...reward,
      kind: next === "quantity" ? "quantity-tier" : "spend-tier",
      tiers: [tier],
      target: { kind: "all" },
      repeatEvery: null,
      repeatCap: null,
      design,
    } as PreviewReward);
    startEdit(tier, null);
    setBasisConfirm(null);
  };
  const requestBasis = (next: PreviewTierV2Basis) => {
    if (next === basis) return;
    if (tiers.length === 0) { confirmBasisSwitch(next); return; }
    setBasisConfirm(next);
  };
  const requestDelete = (tierId: string) => setDeleteConfirm(tierId);
  const confirmDelete = () => {
    if (!deleteConfirm) return;
    onChange({ ...reward, tiers: tiers.filter((tier) => tier.id !== deleteConfirm) } as PreviewReward);
    if (expandedId === deleteConfirm) { setExpandedId(null); setEditOriginal(null); }
    setDeleteConfirm(null);
    setLocalError(null);
  };

  const tierNumber = (index: number) => fmtInt.format(index + 1);
  const rangeText = (tier: PreviewTierRow): string => {
    const { from, to } = previewTierV2Bounds(tier, basis);
    if (from === null && to === null) return m.dash;
    const text = (value: number) => basis === "quantity" ? fmtQty.format(value) : formatMoneyInput(String(value), culture);
    if (from !== null && to !== null) return promotionPreviewText(m.tierRangeSummary, { from: text(from), to: text(to) });
    if (from !== null) return promotionPreviewText(m.tierRangeFromSummary, { from: text(from) });
    return promotionPreviewText(m.tierRangeToSummary, { to: text(to!) });
  };
  const benefitsSummary = (tier: PreviewTierRow): string => {
    const parts: string[] = [];
    const components = previewTierV2Components(tier);
    if (components.percentage?.percentageBps != null) {
      parts.push(promotionPreviewText(m.tierSummaryPercent, { percent: fmtPercent.format(components.percentage.percentageBps / 100) }));
    }
    if (components.fixed?.amountMinor != null) parts.push(moneyText(components.fixed.amountMinor));
    for (const gift of components.gifts) {
      const name = catalogReferenceLabel(gift.giftMeta?.productTitle, gift.giftOfferId, unavailableLabel);
      if (gift.giftMeta?.authorization === "authorized" && name) {
        parts.push(promotionPreviewText(m.tierSummaryGift, { qty: fmtInt.format(gift.giftQty ?? 0), name }));
      } else {
        parts.push(promotionPreviewText(m.tierSummaryGiftPending, { qty: fmtInt.format(gift.giftQty ?? 0) }));
      }
    }
    return parts.length ? parts.join(" · ") : m.dash;
  };

  const giftColumns: GridColumnDef<GiftPickerRow>[] = [
    { id: "product", header: m.tierGiftProductColumn, accessor: (row) => catalogReferenceLabel(row.productTitle, row.offerId, unavailableLabel), width: 280, minWidth: 160, sortable: false, filterable: false, hideable: false, resizable: false, reorderable: false },
    { id: "variant", header: m.tierGiftVariantColumn, accessor: (row) => row.variantLabel, width: 180, minWidth: 120, sortable: false, filterable: false, hideable: false, resizable: false, reorderable: false },
    { id: "seller", header: m.tierGiftSellerColumn, accessor: (row) => catalogReferenceLabel(row.sellerName, row.sellerId, unavailableLabel), width: 180, minWidth: 120, sortable: false, filterable: false, hideable: false, resizable: false, reorderable: false },
    { id: "capability", header: m.tierGiftCapabilityColumn, accessor: (row) => row.capability === "gift-only" ? m.tierGiftCapabilityGiftOnly : m.tierGiftCapabilityBoth, width: 150, minWidth: 110, sortable: false, filterable: false, hideable: false, resizable: false, reorderable: false },
  ];
  const giftQueryAdapter = async (query: { search?: string; page: number; pageSize: number }) => {
    const page = await giftAdapter.readPage({ search: query.search ?? "", page: query.page, pageSize: query.pageSize });
    const rows: GiftPickerRow[] = page.rows.map((row) => ({ ...row, id: row.offerId }));
    return { rows, total: page.total };
  };

  return (
    <div className="space-y-3" data-testid="benefit-tier-editor">
      {/* Top compact row: basis and calculation mode — two direct choices each, no dropdown. */}
      <div className="grid min-w-0 gap-2 sm:grid-cols-2">
        <fieldset className="min-w-0" data-testid="tier-basis-radios">
          <legend className="mb-1 text-[11px] font-bold text-muted">{m.tierBasis}</legend>
          <div className="grid grid-cols-2 rounded-xl border border-border bg-secondary/40 p-1" role="radiogroup" aria-label={m.tierBasis}>
            {([
              { value: "quantity" as const, key: "quantity", label: m.tierBasisQuantity },
              { value: "amount" as const, key: "amount", label: m.tierBasisAmount },
            ]).map((option) => (
              <label key={option.value} className={`relative flex min-h-9 min-w-0 cursor-pointer items-center justify-center rounded-lg px-3 py-2 text-center text-sm transition-colors focus-within:ring-2 focus-within:ring-primary ${basis === option.value ? "bg-surface text-primary font-semibold shadow-sm" : "text-muted hover:text-foreground"}`}>
                <input className="sr-only" type="radio" name={`${reward.id}-tier-basis`} value={option.value} data-testid={`tier-basis-${option.key}`} checked={basis === option.value} onChange={() => requestBasis(option.value)} />
                <span className="min-w-0 break-words">{option.label}</span>
              </label>
            ))}
          </div>
        </fieldset>
        <fieldset className="min-w-0" data-testid="tier-mode-radios">
          <legend className="mb-1 text-[11px] font-bold text-muted">{m.tierMode}</legend>
          <div className="grid grid-cols-2 rounded-xl border border-border bg-secondary/40 p-1" role="radiogroup" aria-label={m.tierMode}>
            {([
              { value: "all-units" as const, key: "final", label: m.tierModeFinal },
              { value: "marginal" as const, key: "cumulative", label: m.tierModeCumulative },
            ]).map((option) => (
              <label key={option.value} className={`relative flex min-h-9 min-w-0 cursor-pointer items-center justify-center rounded-lg px-3 py-2 text-center text-sm transition-colors focus-within:ring-2 focus-within:ring-primary ${reward.mode === option.value ? "bg-surface text-primary font-semibold shadow-sm" : "text-muted hover:text-foreground"}`}>
                <input className="sr-only" type="radio" name={`${reward.id}-tier-mode`} value={option.value} data-testid={`tier-mode-${option.key}`} checked={reward.mode === option.value} onChange={() => onChange({ ...reward, mode: option.value } as PreviewReward)} />
                <span className="min-w-0 break-words">{option.label}</span>
              </label>
            ))}
          </div>
        </fieldset>
      </div>

      {basis === "quantity" && quantitySupport.status !== "authoritative" ? (
        <p role="note" className="rounded-lg border border-warning/40 bg-warning/5 p-2 text-[11px] text-warning" data-testid="tier-quantity-pending">
          {quantitySupport.status === "pending" ? m.tierV2QuantityPendingError : m.tierV2QuantityUnavailableError}
        </p>
      ) : null}

      <div className="flex flex-wrap items-center justify-between gap-2">
        <h4 className="text-sm font-bold text-foreground">{m.tierComponents}</h4>
        <Button type="button" tone="secondary" className="min-h-9 px-4 text-sm font-semibold" data-testid="tier-add" onClick={addTier}>{m.tierAdd}</Button>
      </div>

      {/* One full-width compact summary table; the single active editor expands directly below its row. */}
      <div className="w-full min-w-0 overflow-x-auto rounded-lg border border-border">
        <table className="w-full table-fixed border-collapse text-start text-xs" data-testid="tier-summary-table">
          <colgroup>
            <col className="w-[12%]" />
            <col className="w-[22%]" />
            <col className="w-[46%]" />
            <col className="w-[20%]" />
          </colgroup>
          <thead className="bg-secondary/30">
            <tr>
              <th className="px-2 py-2 text-start">{m.tierNumberCol}</th>
              <th className="px-2 py-2 text-start">{m.tierRangeCol}</th>
              <th className="px-2 py-2 text-start">{m.tierBenefitsCol}</th>
              <th className="px-2 py-2 text-start">{m.tierOperationsCol}</th>
            </tr>
          </thead>
          <tbody>
            {tiers.length === 0 ? (
              <tr><td className="px-2 py-3 text-muted" colSpan={4}>{m.dash}</td></tr>
            ) : tiers.map((tier, index) => {
              const isOpen = expandedId === tier.id;
              const components = previewTierV2Components(tier);
              const bounds = previewTierV2Bounds(tier, basis);
              const overlapWithOther = tiers.some((other) => other.id !== tier.id && previewTierV2Overlaps(tier, other, basis));
              return (
                <TierRows key={tier.id}
                  index={index}
                  tier={tier}
                  isOpen={isOpen}
                  range={rangeText(tier)}
                  benefits={benefitsSummary(tier)}
                  overlap={overlapWithOther}
                  tierNumber={tierNumber(index)}
                  messages={m}
                  onEdit={() => openTier(tier)}
                  editor={isOpen ? (
                    <div className="space-y-3 rounded-lg border border-border bg-surface p-2 text-start" data-testid={`tier-editor-${tier.id}`}>
                      <div className="flex flex-wrap items-center justify-between gap-2">
                        <h5 className="text-xs font-bold text-foreground">{promotionPreviewText(m.tierEditHeading, { n: tierNumber(index) })}</h5>
                        {overlapWithOther ? <Badge tone="danger">{m.tierIssues}</Badge> : null}
                      </div>
                      <div className="grid min-w-0 grid-cols-2 gap-2">
                        {basis === "quantity" ? (
                          <QuantityBoundInput id={`tier-from-${tier.id}`} label={m.tierFrom} value={bounds.from} culture={culture}
                            precision={editPrecision} decimalAllowed={decimalAllowed} messages={m} testId="tier-from-input"
                            invalidText={invalidFields[`tier-from-${tier.id}`] ?? null}
                            onInvalidTextChange={(text) => setFieldInvalid(`tier-from-${tier.id}`, text)}
                            onChange={(value) => writeBounds(tier.id, "from", value)} />
                        ) : (
                          <Field id={`tier-from-${tier.id}`} label={m.tierFrom}>
                            <MoneyInput value={bounds.from} culture={culture} decimalPlaces={currencyDecimals} testId="tier-from-input"
                              invalidText={invalidFields[`tier-from-${tier.id}`] ?? null}
                              onInvalidTextChange={(text) => setFieldInvalid(`tier-from-${tier.id}`, text)}
                              onChange={(value, valid) => { if (valid) writeBounds(tier.id, "from", value); }} />
                          </Field>
                        )}
                        {basis === "quantity" ? (
                          <QuantityBoundInput id={`tier-to-${tier.id}`} label={m.tierTo} value={bounds.to} culture={culture}
                            precision={editPrecision} decimalAllowed={decimalAllowed} messages={m} testId="tier-to-input"
                            invalidText={invalidFields[`tier-to-${tier.id}`] ?? null}
                            onInvalidTextChange={(text) => setFieldInvalid(`tier-to-${tier.id}`, text)}
                            onChange={(value) => writeBounds(tier.id, "to", value)} />
                        ) : (
                          <Field id={`tier-to-${tier.id}`} label={m.tierTo}>
                            <MoneyInput value={bounds.to} culture={culture} decimalPlaces={currencyDecimals} testId="tier-to-input"
                              invalidText={invalidFields[`tier-to-${tier.id}`] ?? null}
                              onInvalidTextChange={(text) => setFieldInvalid(`tier-to-${tier.id}`, text)}
                              onChange={(value, valid) => { if (valid) writeBounds(tier.id, "to", value); }} />
                          </Field>
                        )}
                      </div>
                      <div className="grid min-w-0 gap-2 sm:grid-cols-2">
                        <Field id={`tier-pct-${tier.id}`} label={m.tierPercentageLabel}>
                          <Input type="text" inputMode="decimal" dir="ltr" className="!text-center tabular-nums" data-testid="tier-percent-input"
                            value={components.percentage?.percentageBps == null ? "" : fmtPercent.format(components.percentage.percentageBps / 100)} placeholder={m.dash}
                            onChange={(event) => { const bps = parsePreviewTierPercentageBps(event.target.value, culture); if (bps !== undefined) writePercentage(tier.id, bps); }} />
                        </Field>
                        <Field id={`tier-fixed-${tier.id}`} label={m.tierFixedLabel}>
                          <MoneyInput value={components.fixed?.amountMinor ?? null} culture={culture} decimalPlaces={currencyDecimals}
                            testId="tier-fixed-input" suffix={currencyLabel || undefined}
                            invalidText={invalidFields[`tier-fixed-${tier.id}`] ?? null}
                            onInvalidTextChange={(text) => setFieldInvalid(`tier-fixed-${tier.id}`, text)}
                            onChange={(value, valid) => { if (valid) writeFixed(tier.id, value); }} />
                        </Field>
                      </div>
                      <div className="space-y-1.5" data-testid="tier-gifts-section">
                        <div className="flex flex-wrap items-center justify-between gap-2">
                          <span className="text-xs font-bold text-foreground">{m.tierGiftSection}</span>
                          <Button type="button" tone="secondary" className="min-h-9 px-3 text-xs" data-testid="tier-add-gift" onClick={() => setGiftModalOpen(true)}>{m.tierAddGift}</Button>
                        </div>
                        <p role="note" className="rounded-lg border border-warning/40 bg-warning/5 p-2 text-[11px] text-warning" data-testid="tier-gift-pending-note">
                          {m.tierGiftPendingShort}
                        </p>
                        {components.gifts.length > 0 ? (
                          <div className="space-y-1" data-testid="tier-selected-gifts">
                            {components.gifts.map((gift) => {
                              const offerId = previewTierGiftKey(gift);
                              const fieldKey = `tier-gift-${tier.id}-${offerId}`;
                              const precision = gift.giftBundleId ? 0 : gift.giftQuantityPrecision ?? 0;
                              return (
                                <div key={offerId} className="flex min-w-0 flex-wrap items-center justify-between gap-2 rounded-lg border border-border p-1.5" data-testid={`tier-gift-row-${offerId}`}>
                                  <div className="min-w-0 flex-1">
                                    <p className="break-words text-xs font-bold">{catalogReferenceLabel(gift.giftMeta?.productTitle, gift.giftOfferId, unavailableLabel)}</p>
                                    <p className="text-[11px] text-muted">{[catalogReferenceLabel(gift.giftMeta?.variantLabel, undefined, ""), catalogReferenceLabel(gift.giftMeta?.sellerName, undefined, unavailableLabel)].filter(Boolean).join(" · ")}</p>
                                  </div>
                                  <label className="flex items-center gap-1">
                                    <span className="sr-only">{m.tierGiftQuantityLabel}</span>
                                    <Input type="text" inputMode={precision > 0 ? "decimal" : "numeric"} dir="ltr" className="!w-20 !min-h-9 !text-center tabular-nums" aria-label={m.tierGiftQuantityLabel} data-testid="tier-gift-qty"
                                      value={invalidFields[fieldKey] ?? (gift.giftQty == null ? "" : fmtInt.format(gift.giftQty))} placeholder={m.dash}
                                      onChange={(event) => {
                                        const raw = event.target.value;
                                        const parsed = previewParseTierQuantityInput(raw, precision);
                                        if (parsed.kind === "valid" || parsed.kind === "empty") {
                                          setFieldInvalid(fieldKey, null);
                                          writeGiftQty(tier.id, offerId, parsed.kind === "valid" ? parsed.value : null);
                                        } else setFieldInvalid(fieldKey, raw);
                                      }} />
                                  </label>
                                  <Button type="button" tone="ghost" className="min-h-9 px-2 text-xs text-danger" data-testid="tier-gift-remove" onClick={() => { setFieldInvalid(fieldKey, null); removeGift(tier.id, offerId); }}>{m.tierGiftRemove}</Button>
                                </div>
                              );
                            })}
                          </div>
                        ) : null}
                      </div>
                      {localError ? <p role="alert" className="text-xs font-semibold text-danger" data-testid="tier-local-error">{localError}</p> : null}
                      <div className="flex flex-wrap items-center justify-end gap-2 border-t border-border pt-2">
                        <Button type="button" tone="ghost" className="min-h-9 px-2 text-xs text-danger" data-testid="tier-delete" onClick={() => requestDelete(tier.id)}>{m.tierRemove}</Button>
                        <Button type="button" tone="secondary" className="min-h-9 px-3 text-xs" data-testid="tier-cancel-edit" onClick={cancelEdit}>{m.tierCancelEdit}</Button>
                        <Button type="button" tone="primary" className="min-h-9 px-3 text-xs" data-testid="tier-finish-edit" onClick={finishEdit}>{m.tierFinishEdit}</Button>
                      </div>
                    </div>
                  ) : null}
                />
              );
            })}
          </tbody>
        </table>
      </div>

      <MessageBox open={basisConfirm !== null} title={m.tierBasisSwitchTitle} text={m.tierBasisSwitchText} testId="tier-basis-confirmation"
        onClose={() => setBasisConfirm(null)}
        actions={<>
          <Button type="button" tone="secondary" data-testid="tier-basis-cancel" onClick={() => setBasisConfirm(null)}>{m.tierBasisSwitchCancel}</Button>
          <Button type="button" tone="primary" data-testid="tier-basis-confirm" onClick={() => { if (basisConfirm) confirmBasisSwitch(basisConfirm); }}>{m.tierBasisSwitchConfirm}</Button>
        </>} />
      <MessageBox open={deleteConfirm !== null} title={m.tierRemove} text={m.tierIssues} testId="tier-delete-confirmation"
        onClose={() => setDeleteConfirm(null)}
        actions={<>
          <Button type="button" tone="secondary" data-testid="tier-delete-cancel" onClick={() => setDeleteConfirm(null)}>{m.tierBasisSwitchCancel}</Button>
          <Button type="button" tone="danger" data-testid="tier-delete-confirm" onClick={confirmDelete}>{m.tierRemove}</Button>
        </>} />
      {giftModalOpen ? (
        <AppGridSelectionDialog<GiftPickerRow>
          open
          onClose={() => setGiftModalOpen(false)}
          validateSelection={(rows) => {
            const existing = tiers.find(t => t.id === expandedId)?.benefits?.filter(b => b.kind === "gift-pack") ?? [];
            const keys = new Set(existing.map(previewTierGiftKey));
            rows.forEach(row => keys.add(row.offerId));
            return keys.size > 20 || rows.some(row => row.authorization !== "authorized") ? m.tierV2GiftPendingError : null;
          }}
          onConfirm={(rows) => {
            if (expandedId) patchTier(expandedId, tier => {
              const benefits = [...(tier.benefits ?? [])];
              for (const row of rows) {
                const index = benefits.findIndex(b => b.kind === "gift-pack" && previewTierGiftKey(b) === row.offerId);
                const existing = index >= 0 ? benefits[index] : undefined;
                const next: PreviewTierBenefit = {
                  ...existing, kind: "gift-pack", percentageBps: null, amountMinor: null,
                  giftOfferId: row.offerId, giftQty: existing?.giftQty ?? 1,
                  giftQuantityPrecision: row.quantityPrecision ?? null, giftQuantityStep: row.quantityStep ?? null,
                  giftMeta: { productTitle: row.productTitle, variantLabel: row.variantLabel,
                    sellerName: row.sellerName, capability: row.capability,
                    authorization: row.authorization === "authorized" ? "authorized" : "pending" },
                };
                if (index >= 0) benefits[index] = next; else benefits.push(next);
              }
              return { ...tier, benefits };
            });
            setGiftModalOpen(false);
          }
          title={m.tierAddGift}
          description={m.tierGiftPendingLong}
          columns={giftColumns}
          queryAdapter={giftQueryAdapter}
          locale={legacyResourceLocaleForCulture(culture)}
          culture={culture}
          direction={registry.locale.direction}
          gridId="promotion-tier-gift-offer-selector"
          testId="tier-gift-picker"
          allLabel={m.tierGiftProductColumn}
          selectedLabel={m.tierAddGift}
          confirmLabel={m.tierBasisSwitchConfirm}
          cancelLabel={m.tierBasisSwitchCancel}
          emptyLabel={m.tierGiftPendingLong}
          clearLabel={m.tierBasisSwitchCancel}
          rowNoun={{ fa: m.tierGiftProductColumn, en: m.tierGiftProductColumn }}
          pickerOptions={{ pageSize: 20, searchDebounceMs: 300 }}
        />
      ) : null}
    </div>
  );
}

function TierRows({ index, tier, isOpen, range, benefits, overlap, tierNumber, messages, onEdit, editor }: {
  index: number;
  tier: PreviewTierRow;
  isOpen: boolean;
  range: string;
  benefits: string;
  overlap: boolean;
  tierNumber: string;
  messages: ReturnType<typeof promotionPreviewMessagesFor>;
  onEdit: () => void;
  editor: React.ReactNode;
}) {
  void overlap;
  return (
    <>
      <tr className={`border-t border-border align-top ${isOpen ? "bg-primary/5" : ""}`} data-testid={`tier-summary-row-${index}`} data-tier-id={tier.id}>
        <td className="px-2 py-2 font-bold tabular-nums">{tierNumber}</td>
        <td className="break-words px-2 py-2 tabular-nums">{range}</td>
        <td className="break-words px-2 py-2">{benefits}</td>
        <td className="px-2 py-2">
          <Button type="button" tone="secondary" className="min-h-8 px-2 text-[11px]" data-testid={`tier-edit-${index}`}
            aria-label={`${messages.tierEditAction} ${tierNumber}`} aria-expanded={isOpen} onClick={onEdit}>
            {messages.tierEditAction}
          </Button>
        </td>
      </tr>
      {isOpen ? (
        <tr data-testid="tier-editor-row" className="border-t border-border bg-secondary/10">
          <td colSpan={4} className="p-2">{editor}</td>
        </tr>
      ) : null}
    </>
  );
}
