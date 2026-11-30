"use client";

/**
 * TOOBA-PROMOTION-P0 — پیکربندی پله‌ها (پیش‌نمایش طراحی).
 *
 * دو خانوادهٔ پله:
 * - «پلهٔ تعدادی» روی تعداد اقلام هدف؛
 * - «پلهٔ مبلغ خرید» روی جمع سبد.
 * در هر دو، پلهٔ بالاتر جایگزین پلهٔ پایین است (جمع نمی‌شوند). آستانه‌ها باید اکیداً صعودی و
 * بدون تکرار باشند؛ هر پله دقیقاً یک نوع تخفیف (درصد یا مبلغ ثابت) دارد.
 */

import { Button, Card, Field, Input, Select, Badge } from "../../../../design-system";
import {
  previewLineTotal,
  previewNewReward,
  previewNewTierRow,
  previewSelectLines,
  previewTierForQuantity,
  previewTierForSpend,
  type PreviewCampaign,
  type PreviewCartFixture,
  type PreviewLocale,
  type PreviewReward,
  type PreviewTierRow,
} from "./preview-model.ts";
import {
  formatPreviewMoney,
  formatPreviewNumber,
  formatPreviewPercent,
  previewRewardKindLabel,
  type PreviewMessages,
} from "./preview-i18n.ts";

type TierProblem = "empty" | "unordered" | "duplicate" | "missing-value";

const TIER_PROBLEM_KEYS = {
  empty: "tierProblemEmpty",
  unordered: "tierProblemUnordered",
  duplicate: "tierProblemDuplicate",
  "missing-value": "tierProblemValue",
} as const satisfies Record<TierProblem, keyof PreviewMessages>;

function thresholdOf(tier: PreviewTierRow, mode: "quantity" | "spend"): number | null {
  return mode === "quantity" ? tier.minQuantity : tier.minSubtotalMinor;
}

function tierProblems(tiers: readonly PreviewTierRow[], mode: "quantity" | "spend"): TierProblem[] {
  if (tiers.length === 0) return ["empty"];
  const problems: TierProblem[] = [];
  const thresholds = tiers.map((tier) => thresholdOf(tier, mode));
  if (thresholds.some((value) => value === null)) problems.push("missing-value");
  const numeric = thresholds.filter((value): value is number => value !== null);
  if (new Set(numeric).size !== numeric.length) problems.push("duplicate");
  for (let index = 1; index < numeric.length; index += 1) {
    if (numeric[index]! <= numeric[index - 1]!) {
      problems.push("unordered");
      break;
    }
  }
  if (tiers.some((tier) => (tier.percentageBps === null || tier.percentageBps <= 0) && (tier.fixedAmountMinor === null || tier.fixedAmountMinor <= 0))) {
    problems.push("missing-value");
  }
  return problems;
}

function TierRow({
  tier,
  index,
  mode,
  locale,
  messages,
  onChange,
  onRemove,
}: {
  tier: PreviewTierRow;
  index: number;
  mode: "quantity" | "spend";
  locale: PreviewLocale;
  messages: PreviewMessages;
  onChange: (tier: PreviewTierRow) => void;
  onRemove: () => void;
}) {
  const usesFixed = tier.percentageBps === null;
  return (
    <div className="grid gap-2 rounded-lg border border-border p-2 sm:grid-cols-4 sm:items-end" data-testid={`promotion-preview-tier-${tier.id}`}>
      <Field id={`tier-${tier.id}-threshold`} label={mode === "quantity" ? messages.leafNumberHintCount : messages.tierThreshold}>
        <Input
          type="number"
          inputMode="numeric"
          min={1}
          step={mode === "quantity" ? 1 : 100000}
          dir="ltr"
          value={String(thresholdOf(tier, mode) ?? "")}
          onChange={(event) => {
            const parsed = Number(event.target.value);
            const value = Number.isFinite(parsed) && parsed > 0 ? Math.round(parsed) : null;
            onChange(
              mode === "quantity"
                ? { ...tier, minQuantity: value, minSubtotalMinor: null }
                : { ...tier, minSubtotalMinor: value, minQuantity: null },
            );
          }}
        />
      </Field>
      <Field id={`tier-${tier.id}-mode`} label={messages.tierDiscount}>
        <Select
          value={usesFixed ? "fixed" : "percentage"}
          onChange={(event) =>
            onChange(
              event.target.value === "fixed"
                ? { ...tier, percentageBps: null, fixedAmountMinor: tier.fixedAmountMinor ?? 100000 }
                : { ...tier, percentageBps: tier.percentageBps ?? 500, fixedAmountMinor: null },
            )
          }
        >
          <option value="percentage">{messages.percentage}</option>
          <option value="fixed">{messages.tierFixedAmount}</option>
        </Select>
      </Field>
      <Field id={`tier-${tier.id}-value`} label={usesFixed ? messages.tierFixedAmount : messages.percentage}>
        {usesFixed ? (
          <Input
            type="number"
            inputMode="numeric"
            min={0}
            step={1000}
            dir="ltr"
            value={tier.fixedAmountMinor === null ? "" : String(tier.fixedAmountMinor)}
            onChange={(event) => {
              const parsed = Number(event.target.value);
              onChange({ ...tier, fixedAmountMinor: Number.isFinite(parsed) && parsed > 0 ? parsed : null });
            }}
          />
        ) : (
          <Input
            type="number"
            inputMode="decimal"
            min={0}
            max={100}
            step={0.5}
            dir="ltr"
            value={tier.percentageBps === null ? "" : String(tier.percentageBps / 100)}
            onChange={(event) => {
              const parsed = Number(event.target.value);
              onChange({ ...tier, percentageBps: Number.isFinite(parsed) && parsed > 0 ? Math.round(parsed * 100) : null });
            }}
          />
        )}
      </Field>
      <Button type="button" tone="ghost" className="px-2 text-[11px] text-danger" onClick={onRemove}>
        {messages.tierRemoveRow}
      </Button>
      <p className="text-[11px] text-muted sm:col-span-4">
        {index + 1}.{" "}
        {usesFixed
          ? formatPreviewMoney(tier.fixedAmountMinor ?? 0, locale)
          : formatPreviewPercent(tier.percentageBps ?? 0, locale)}{" "}
        · {messages.tierThreshold}{" "}
        {mode === "quantity"
          ? formatPreviewNumber(tier.minQuantity ?? 0, locale)
          : formatPreviewMoney(tier.minSubtotalMinor ?? 0, locale)}
      </p>
    </div>
  );
}

export function PreviewTierEditor({
  campaign,
  cart,
  locale,
  messages,
  onChange,
}: {
  campaign: PreviewCampaign;
  cart: PreviewCartFixture;
  locale: PreviewLocale;
  messages: PreviewMessages;
  onChange: (rewards: PreviewReward[]) => void;
}) {
  const tierRewards = campaign.rewards.filter(
    (reward): reward is Extract<PreviewReward, { kind: "quantity-tier" | "spend-tier" }> =>
      reward.kind === "quantity-tier" || reward.kind === "spend-tier",
  );

  const replaceReward = (reward: PreviewReward) =>
    onChange(campaign.rewards.map((item) => (item.id === reward.id ? reward : item)));

  const appendTier = (reward: PreviewReward, mode: "quantity" | "spend") => {
    if (reward.kind !== "quantity-tier" && reward.kind !== "spend-tier") return;
    const last = reward.tiers[reward.tiers.length - 1];
    const nextIndex = reward.tiers.length + 1;
    const next =
      mode === "quantity"
        ? previewNewTierRow(`${reward.id}-t${nextIndex}`, (last?.minQuantity ?? 0) + 1, null)
        : previewNewTierRow(`${reward.id}-t${nextIndex}`, null, (last?.minSubtotalMinor ?? 0) + 1_000_000);
    replaceReward({ ...reward, tiers: [...reward.tiers, next] });
  };

  const updateTier = (reward: PreviewReward, tierId: string, next: PreviewTierRow) => {
    if (reward.kind !== "quantity-tier" && reward.kind !== "spend-tier") return;
    replaceReward({ ...reward, tiers: reward.tiers.map((tier) => (tier.id === tierId ? next : tier)) });
  };

  const removeTier = (reward: PreviewReward, tierId: string) => {
    if (reward.kind !== "quantity-tier" && reward.kind !== "spend-tier") return;
    replaceReward({ ...reward, tiers: reward.tiers.filter((tier) => tier.id !== tierId) });
  };

  return (
    <section className="space-y-3" data-testid="promotion-preview-tiers">
      <div className="flex flex-wrap items-end justify-between gap-2">
        <div>
          <h2 className="text-lg font-black text-foreground">{messages.tiersTitle}</h2>
          <p className="mt-1 max-w-2xl text-xs text-muted">{messages.tiersSubtitle}</p>
        </div>
        <Badge tone={tierRewards.length > 0 ? "info" : "warning"}>
          {messages.tierCountQuantity.replace("{count}", String(tierRewards.filter((reward) => reward.kind === "quantity-tier").length))}
          {" · "}
          {messages.tierCountSpend.replace("{count}", String(tierRewards.filter((reward) => reward.kind === "spend-tier").length))}
        </Badge>
      </div>

      {tierRewards.length === 0 ? (
        <Card className="!p-3">
          <p className="text-xs text-muted">{messages.tierNoRewards}</p>
          <div className="mt-2 flex flex-wrap gap-2">
            <Button
              type="button"
              onClick={() => onChange([...campaign.rewards, previewNewReward("quantity-tier", "r-quantity-tier")])}
            >
              {messages.kindQuantityTier}
            </Button>
            <Button
              type="button"
              tone="secondary"
              onClick={() => onChange([...campaign.rewards, previewNewReward("spend-tier", "r-spend-tier")])}
            >
              {messages.kindSpendTier}
            </Button>
          </div>
        </Card>
      ) : null}

      {tierRewards.map((reward) => {
        const mode: "quantity" | "spend" = reward.kind === "quantity-tier" ? "quantity" : "spend";
        const problems = tierProblems(reward.tiers, mode);
        const selectedLines = "target" in reward ? previewSelectLines(reward.target, cart.lines) : cart.lines;
        const quantity = selectedLines.reduce((sum, line) => sum + line.quantity, 0);
        const subtotal = selectedLines.reduce((sum, line) => sum + previewLineTotal(line), 0);
        const matched =
          mode === "quantity" ? previewTierForQuantity(reward.tiers, quantity) : previewTierForSpend(reward.tiers, subtotal);
        return (
          <Card key={reward.id} className="!p-3" data-testid={`promotion-preview-tier-reward-${reward.id}`}>
            <div className="flex flex-wrap items-center justify-between gap-2">
              <h3 className="text-sm font-black text-foreground">
                {previewRewardKindLabel(reward.kind, locale)}
                <span className="ms-1 font-mono text-[10px] text-muted" dir="ltr">
                  {reward.id}
                </span>
              </h3>
              <div className="flex flex-wrap items-center gap-1">
                <Badge tone={problems.length === 0 ? "success" : "danger"}>
                  {problems.length === 0 ? messages.treeValid : messages[TIER_PROBLEM_KEYS[problems[0]!]]}
                </Badge>
                <Button type="button" tone="secondary" className="px-2 text-[11px]" onClick={() => appendTier(reward, mode)}>
                  {messages.tierAddRow}
                </Button>
              </div>
            </div>

            {problems.length > 0 ? (
              <ul className="mt-1 space-y-0.5">
                {[...new Set(problems)].map((problem) => (
                  <li key={problem} className="text-[11px] font-bold text-danger">
                    {messages[TIER_PROBLEM_KEYS[problem]]}
                  </li>
                ))}
              </ul>
            ) : null}

            <div className="mt-2 space-y-2">
              {reward.tiers.map((tier, index) => (
                <TierRow
                  key={tier.id}
                  tier={tier}
                  index={index}
                  mode={mode}
                  locale={locale}
                  messages={messages}
                  onChange={(next) => updateTier(reward, tier.id, next)}
                  onRemove={() => removeTier(reward, tier.id)}
                />
              ))}
            </div>

            <p className="mt-2 text-[11px] text-muted">
              {messages.tierCurrentCart.replace(
                "{tier}",
                matched ? (mode === "quantity" ? String(matched.minQuantity ?? "") : formatPreviewMoney(matched.minSubtotalMinor ?? 0, locale)) : messages.dash,
              )}
              {" · "}
              {messages.tierMatched}: {matched ? (matched.percentageBps !== null ? formatPreviewPercent(matched.percentageBps, locale) : formatPreviewMoney(matched.fixedAmountMinor ?? 0, locale)) : messages.dash}
            </p>
            <p className="text-[11px] text-muted">{messages.tierHintOrder}</p>
          </Card>
        );
      })}

      {tierRewards.length > 0 ? (
        <div className="flex flex-wrap gap-2">
          <Button type="button" tone="secondary" className="px-2 text-[11px]" onClick={() => onChange([...campaign.rewards, previewNewReward("quantity-tier", `r-quantity-tier-${campaign.rewards.length + 1}`)])}>
            {messages.tierAddReward}
          </Button>
          <Button type="button" tone="ghost" className="px-2 text-[11px]" onClick={() => onChange([...campaign.rewards, previewNewReward("spend-tier", `r-spend-tier-${campaign.rewards.length + 1}`)])}>
            {messages.kindSpendTier}
          </Button>
        </div>
      ) : null}

      <p className="text-[11px] text-muted">{messages.nothingSaved}</p>
    </section>
  );
}
