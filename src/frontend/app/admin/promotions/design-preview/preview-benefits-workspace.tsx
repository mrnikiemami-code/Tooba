"use client";

/** TOOBA-S11-A BENEFITS-V2 — one unified Benefits workspace (list + catalog + transactional editor). */

import { useMemo, useRef, useState } from "react";
import { Badge, Button, Dialog, MessageBox, ToastRegion } from "../../../../design-system";
import { CircleDollarSign, Gift, Layers, Percent, ShieldAlert, Star, Tag, Truck, Wallet } from "lucide-react";
import { useRegistryLocale } from "../../../../lib/i18n/locale-context.tsx";
import { promotionPreviewMessagesFor, promotionPreviewText } from "../../../../lib/i18n/promotion-preview-messages.ts";
import { PREVIEW_SHARED_BUNDLE } from "./preview-model-final-preview.ts";
import { PREVIEW_OFFERS } from "./preview-fixtures-catalog.ts";
import type { PreviewReward } from "./preview-model-rewards.ts";
import type { PreviewConditionNode, PreviewLocale } from "./preview-model.ts";
import type { PreviewMessages } from "./preview-i18n.ts";
import type { PreviewBenefitUiType } from "./preview-model-benefits-v2.ts";
import {
  PREVIEW_BENEFIT_CATALOG, previewBenefitBlockingDesignIssues, previewBenefitBlockingIssues, previewBenefitUiType, previewNewBenefitDraft,
} from "./preview-model-benefits-v2.ts";
import { PreviewBenefitTypeEditor } from "./preview-benefit-type-editor.tsx";
import { previewRuleSelectsItems } from "./preview-model-final-preview.ts";

type Messages = ReturnType<typeof promotionPreviewMessagesFor>;

const TYPE_KEYS = {
  percentage: "familyPercentage",
  fixed: "familyFixed",
  "set-price": "familySetPrice",
  tiered: "familyTiered",
  "gift-product": "familyGiftProduct",
  "gift-bundle": "familyGiftBundle",
  "gift-choice": "familyGiftChoice",
  shipping: "familyShipping",
  cashback: "familyCashback",
  loyalty: "familyLoyalty",
} as const satisfies Record<PreviewBenefitUiType, keyof Messages>;

const TYPE_DESC_KEYS = {
  percentage: "typePercentageDesc",
  fixed: "typeFixedDesc",
  "set-price": "typeSetPriceDesc",
  tiered: "typeTieredDesc",
  "gift-product": "typeGiftProductDesc",
  "gift-bundle": "typeGiftBundleDesc",
  "gift-choice": "typeGiftChoiceDesc",
  shipping: "typeShippingDesc",
  cashback: "typeCashbackDesc",
  loyalty: "typeLoyaltyDesc",
} as const satisfies Record<PreviewBenefitUiType, keyof Messages>;

const ICONS = { percentage: Percent, fixed: CircleDollarSign, "set-price": Tag, tiered: Layers, "gift-product": Gift, "gift-bundle": Gift, "gift-choice": Gift, shipping: Truck, cashback: Wallet, loyalty: Star } as const;

export function PreviewBenefitsWorkspace({
  rewards, condition, currency, edition, locale, messages, onChange, onDelete,
}: {
  rewards: readonly PreviewReward[];
  condition: PreviewConditionNode;
  currency: string;
  edition: "single-store" | "marketplace-platform" | "marketplace-seller";
  locale: PreviewLocale;
  messages: PreviewMessages;
  onChange: (rewards: PreviewReward[]) => void;
  onDelete: (rewardId: string) => void;
}) {
  const registry = useRegistryLocale();
  const m = promotionPreviewMessagesFor(registry.locale.culture);
  const culture = registry.locale.culture;
  const matchedAvailable = previewRuleSelectsItems(condition);
  const serial = useRef(1);
  const [dialog, setDialog] = useState<null | { step: "catalog" } | { step: "edit"; type: PreviewBenefitUiType | "legacy"; draft: PreviewReward; isNew: boolean }>(null);
  const [editorIssues, setEditorIssues] = useState(false);
  const [blocked, setBlocked] = useState(false);
  const [pendingDelete, setPendingDelete] = useState<string | null>(null);
  const [notice, setNotice] = useState<string | null>(null);
  const noticeTimer = useRef<number | null>(null);

  const fmt = useMemo(() => new Intl.NumberFormat(culture), [culture]);
  const money = (minor: number) => `${fmt.format(Math.round(minor))} ${currency}`;
  const percent = (bps: number) => `${fmt.format(bps / 100)}%`;
  const bundleLabel = (label: Record<string, string>) => label[culture.toLowerCase().startsWith("fa") ? "lang-fa" : "lang-en"];
  const offerLabel = (id: string) => PREVIEW_OFFERS.find((offer) => offer.id === id)?.labels[culture.toLowerCase().startsWith("fa") ? "lang-fa" : "lang-en"] ?? id;

  const toast = (message: string) => {
    setNotice(message);
    if (noticeTimer.current) window.clearTimeout(noticeTimer.current);
    noticeTimer.current = window.setTimeout(() => setNotice(null), 3500);
  };

  const summary = (reward: PreviewReward): string => {
    switch (reward.kind) {
      case "line-percentage":
      case "cart-percentage": return percent(reward.percentageBps);
      case "line-fixed":
      case "cart-fixed": return `${money(reward.amountMinor)} · ${m[reward.design?.amountBasis === "per-unit" ? "basisPerUnit" : "basisTotal"]}`;
      case "line-target-price": return `${m.spUnit} · ${m.spSpecial} ${money(reward.priceMinor)}`;
      case "bundle-price": return `${m.spBundle} · ${money(reward.priceMinor)}`;
      case "quantity-tier":
      case "spend-tier": return `${m[reward.kind === "quantity-tier" ? "tierBasisQuantity" : "tierBasisAmount"]} · ${fmt.format(reward.tiers.length)}`;
      case "gift-line": return reward.giftMode === "pack"
        ? `${bundleLabel(PREVIEW_SHARED_BUNDLE.labels)} × ${fmt.format(reward.giftQty)}`
        : reward.giftMode === "choice"
          ? `${m.giftChoiceCount}: ${fmt.format(reward.chooseCount ?? 1)}`
          : `${offerLabel(reward.giftVariantId)} × ${fmt.format(reward.giftQty)}`;
      case "shipping": return reward.mode === "free" ? messages.shippingFree : reward.mode === "percentage" ? percent(reward.percentageBps ?? 0) : money(reward.amountMinor ?? 0);
      case "deferred-credit": return `${m.cbFuture} · ${reward.mode === "percentage" ? percent(reward.percentageBps ?? 0) : money(reward.amountMinor ?? 0)}`;
      case "loyalty-points": return reward.mode === "fixed" ? `${fmt.format(reward.fixedPoints)} ${m.lpFixed}` : `${fmt.format(reward.design?.pointsPerIncrement ?? 10)} / ${money(reward.design?.incrementMinor ?? 100000)}`;
      case "nth-item":
      case "referral": return "";
    }
  };

  const scope = (reward: PreviewReward): string => {
    const design = (reward as { design?: { targetMode?: string } }).design;
    const mode = design?.targetMode;
    if (reward.kind === "line-percentage" || reward.kind === "line-fixed" || reward.kind === "deferred-credit") {
      if (mode === "matched") return m.targetMatched;
      if (mode === "selected") return m.targetSelected;
      return m.targetCartPlatform;
    }
    if (reward.kind === "line-target-price") return m.targetSelected;
    if (reward.kind === "quantity-tier" || reward.kind === "spend-tier") return m.tierBasis;
    return "";
  };

  const issuesFor = (reward: PreviewReward): number =>
    previewBenefitBlockingIssues(reward).length + previewBenefitBlockingDesignIssues(reward).length;

  const openAdd = () => { setEditorIssues(false); setDialog({ step: "catalog" }); };
  const openEdit = (reward: PreviewReward) => {
    const type = previewBenefitUiType(reward);
    setEditorIssues(false);
    setDialog({ step: "edit", type, draft: { ...reward }, isNew: false });
  };
  const startEditor = (type: PreviewBenefitUiType) => {
    const id = `benefit-${serial.current++}`;
    setDialog({ step: "edit", type, draft: previewNewBenefitDraft(type, id, matchedAvailable), isNew: true });
    setEditorIssues(false);
  };
  const cancelDialog = () => { setDialog(null); setEditorIssues(false); setBlocked(false); };
  const patchDraft = (next: PreviewReward) => {
    setDialog((current) => current && current.step === "edit" ? { ...current, draft: next } : current);
    setEditorIssues(false);
  };
  const saveDraft = () => {
    if (!dialog || dialog.step !== "edit") return;
    const matchedInvalid = (dialog.draft as { design?: { targetMode?: string } }).design?.targetMode === "matched" && !matchedAvailable;
    const issues = previewBenefitBlockingIssues(dialog.draft).length + previewBenefitBlockingDesignIssues(dialog.draft).length;
    if (issues > 0 || matchedInvalid) { setEditorIssues(true); setBlocked(true); return; }
    const draft = dialog.draft;
    if (dialog.isNew) onChange([...rewards, draft]);
    else onChange(rewards.map((reward) => reward.id === draft.id ? draft : reward));
    setDialog(null);
    toast(m.benefitSaved);
  };
  const removeReward = (rewardId: string) => {
    onDelete(rewardId);
    setPendingDelete(null);
    toast(m.benefitDeleted);
  };

  const incomplete = rewards.filter((reward) => issuesFor(reward) > 0).length;
  const empty = rewards.length === 0;

  return (
    <section className="min-w-0 space-y-3" dir={registry.locale.direction} lang={culture} data-testid="promotion-benefits-workspace">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <div className="flex flex-wrap items-center gap-2">
          <h2 className="text-lg font-black text-foreground">{m.benefitsTitle}</h2>
          <span data-testid="benefit-count"><Badge tone="neutral">{promotionPreviewText(m.benefitsCount, { count: fmt.format(rewards.length) })}</Badge></span>
          {incomplete > 0 ? <Badge tone="warning">{m.benefitIncomplete} · {fmt.format(incomplete)}</Badge> : null}
        </div>
        {empty ? null : <Button type="button" onClick={openAdd} data-testid="benefit-add">{m.benefitAdd}</Button>}
      </div>

      {empty ? (
        <div className="rounded-xl border border-dashed border-border bg-surface p-6 text-center" data-testid="benefit-empty">
          <p className="text-sm font-bold text-foreground">{m.benefitEmptyTitle}</p>
          <p className="mt-1 text-xs text-muted">{m.benefitEmptyHint}</p>
          <Button type="button" className="mt-3" onClick={openAdd} data-testid="benefit-add">{m.benefitAdd}</Button>
        </div>
      ) : (
        <ul className="space-y-1.5" data-testid="benefit-list">
          {rewards.map((reward) => {
            const type = previewBenefitUiType(reward);
            const Icon = type === "legacy" ? ShieldAlert : ICONS[type];
            const issues = issuesFor(reward);
            return (
              <li key={reward.id} className="flex min-w-0 flex-wrap items-center gap-2 rounded-lg border border-border bg-surface px-3 py-2" data-testid={`benefit-row-${reward.id}`}>
                <span className="flex size-8 shrink-0 items-center justify-center rounded-full bg-secondary text-foreground"><Icon size={16} aria-hidden /></span>
                <div className="min-w-0 flex-1">
                  <div className="flex min-w-0 flex-wrap items-center gap-1.5">
                    <span className="text-sm font-bold text-foreground">{type === "legacy" ? m.legacyBenefitType : m[TYPE_KEYS[type]]}</span>
                    {issues > 0 ? <Badge tone="warning" data-testid={`benefit-status-${reward.id}`}>{m.benefitIncomplete}</Badge> : null}
                  </div>
                  <p className="mt-0.5 min-w-0 break-words text-[11px] text-muted">
                    {summary(reward)}{scope(reward) ? ` · ${scope(reward)}` : ""}
                  </p>
                </div>
                <div className="flex shrink-0 items-center gap-1">
                  <Button type="button" tone="ghost" className="px-2 text-xs" onClick={() => openEdit(reward)} data-testid={`benefit-edit-${reward.id}`}>{messages.edit}</Button>
                  <Button type="button" tone="ghost" className="px-2 text-xs text-danger" onClick={() => setPendingDelete(reward.id)} data-testid={`benefit-delete-${reward.id}`}>{messages.remove}</Button>
                </div>
              </li>
            );
          })}
        </ul>
      )}

      {dialog ? (
        <Dialog open onClose={cancelDialog} title={dialog.step === "catalog" ? m.benefitEditorAdd : dialog.type === "legacy" ? m.legacyBenefitType : m.benefitEditorEdit} showCloseButton={false} size="xl" contained>
          <div className="flex min-h-0 flex-1 flex-col gap-3" data-testid="benefit-dialog">
            {dialog.step === "catalog" ? (
              <div className="min-h-0 flex-1 space-y-3 overflow-y-auto pe-1" data-testid="benefit-catalog">
                <p className="text-xs text-muted">{m.benefitCatalogHint}</p>
                {(["price", "gifts", "other"] as const).map((group) => (
                  <div key={group} className="space-y-1.5">
                    <p className="text-[11px] font-bold uppercase tracking-wide text-muted">{m[group === "price" ? "catalogPriceGroup" : group === "gifts" ? "catalogGiftsGroup" : "catalogOtherGroup"]}</p>
                    <div className="grid gap-1.5 sm:grid-cols-2">
                      {PREVIEW_BENEFIT_CATALOG.filter((entry) => entry.group === group).map((entry) => {
                        const Icon = ICONS[entry.type];
                        return (
                          <button key={entry.type} type="button" className="flex min-w-0 items-center gap-2 rounded-lg border border-border bg-surface p-2 text-start hover:border-primary/50"
                            onClick={() => startEditor(entry.type)} data-testid={`benefit-catalog-${entry.type}`}>
                            <span className="flex size-8 shrink-0 items-center justify-center rounded-full bg-secondary"><Icon size={16} aria-hidden /></span>
                            <span className="min-w-0">
                              <span className="block text-sm font-bold text-foreground">{m[TYPE_KEYS[entry.type]]}</span>
                              <span className="block text-[11px] text-muted">{m[TYPE_DESC_KEYS[entry.type]]}</span>
                            </span>
                          </button>
                        );
                      })}
                    </div>
                  </div>
                ))}
              </div>
            ) : (
              <>
                <div className="flex flex-wrap items-center gap-2">
                  <Badge tone="neutral">{dialog.type === "legacy" ? m.legacyBenefitType : m[TYPE_KEYS[dialog.type]]}</Badge>
                  {editorIssues ? <Badge tone="warning">{m.benefitIncomplete}</Badge> : null}
                </div>
                <div className="min-h-0 flex-1 overflow-y-auto pe-1" data-testid="benefit-editor-body">
                  {dialog.type === "legacy" ? (
                    <div data-testid="benefit-editor-legacy"><p role="note" className="rounded-lg border border-warning/40 bg-warning/5 p-3 text-xs text-warning">{m.legacyBenefitNote}</p></div>
                  ) : (
                    <PreviewBenefitTypeEditor type={dialog.type} reward={dialog.draft} currency={currency} edition={edition}
                      matchedAvailable={matchedAvailable} locale={locale} messages={messages} onChange={patchDraft} />
                  )}
                </div>
              </>
            )}
            <div className="flex shrink-0 flex-wrap items-center justify-between gap-2 border-t border-border pt-2">
              <div className="flex flex-wrap gap-2">
                {dialog.step === "edit" && dialog.isNew ? (
                  <Button type="button" tone="ghost" onClick={() => { setDialog({ step: "catalog" }); setEditorIssues(false); }} data-testid="benefit-editor-back">{m.benefitEditorBack}</Button>
                ) : null}
              </div>
              <div className="flex flex-wrap gap-2">
                <Button type="button" tone="secondary" onClick={cancelDialog} data-testid="benefit-editor-cancel">{m.cancelBenefit}</Button>
                {dialog.step === "edit" && dialog.type !== "legacy" ? (
                  <Button type="button" onClick={saveDraft} data-testid="benefit-editor-save">{m.saveBenefit}</Button>
                ) : null}
              </div>
            </div>
          </div>
        </Dialog>
      ) : null}

      <MessageBox open={blocked} title={m.benefitSaveBlockedTitle} text={m.benefitSaveBlocked} testId="benefit-save-blocked" onClose={() => setBlocked(false)} />

      <MessageBox open={pendingDelete !== null} title={m.deleteBenefitTitle} text={m.deleteBenefitHint} testId="benefit-delete-confirmation"
        onClose={() => setPendingDelete(null)}
        actions={<>
          <Button type="button" tone="secondary" onClick={() => setPendingDelete(null)}>{m.cancelBenefit}</Button>
          <Button type="button" tone="danger" onClick={() => pendingDelete && removeReward(pendingDelete)} data-testid="benefit-delete-confirm">{m.deleteBenefitConfirm}</Button>
        </>} />

      <ToastRegion message={notice} />
    </section>
  );
}
