/**
 * S11-A ITEM-SCOPE-REFACTOR — independent rule management (preview model only).
 * Rules carry stable RuleIds; Items scope, conditions and benefits belong to a rule.
 * Legacy campaign-level fixtures stay legacy (no silent conversion): rules array absent.
 */
import type { PreviewCampaign, PreviewRule } from "./preview-model-campaign.ts";
import { previewCloneCondition, previewCloneReward, previewEmptyScope } from "./preview-model-campaign.ts";
import { previewCampaignRules } from "./preview-model-campaign.ts";
import { previewNewGroup, type PreviewConditionNode, type PreviewFactField, type PreviewPredicate } from "./preview-model-conditions.ts";
import { previewEmptyItemScope, type PreviewItemScope } from "./preview-model-item-scope.ts";
import type { OwnerConditionType } from "./preview-owner-conditions.ts";
import type { PreviewReward } from "./preview-model-rewards.ts";
import { previewPruneFundingV2 } from "./preview-funding-model.ts";
import { previewPruneLimitsV2 } from "./preview-limits-model.ts";

export const PREVIEW_ITEM_CONDITION_TYPES: readonly OwnerConditionType[] = ["offer", "variant", "brand", "category", "seller"];
export const PREVIEW_ITEM_FACT_FIELDS: readonly PreviewFactField[] = ["offerId", "variantId", "categoryId", "brandId", "sellerPartyId"];

export function previewConditionIsItemPredicate(predicate: PreviewPredicate): boolean {
  if (predicate.ownerCondition) return PREVIEW_ITEM_CONDITION_TYPES.includes(predicate.ownerCondition.type);
  return PREVIEW_ITEM_FACT_FIELDS.includes(predicate.field);
}

/** Legacy campaigns without explicit rules keep the single campaign-level authoring unit (read-only/pending). */
export function previewIsLegacyRuleModel(campaign: PreviewCampaign): boolean {
  return !Array.isArray(campaign.rules);
}

export function previewRuleList(campaign: PreviewCampaign): PreviewRule[] {
  return previewCampaignRules(campaign);
}

/** The save/review gate requires a benefit for every rule, including legacy campaigns. */
export function previewHasRuleWithoutBenefits(campaign: PreviewCampaign): boolean {
  const rules = previewRuleList(campaign);
  return rules.length === 0 || rules.some(rule => rule.rewards.length === 0);
}

export function previewActiveRuleId(campaign: PreviewCampaign): string {
  const rules = previewRuleList(campaign);
  if (rules.length === 0) return "";
  return rules.find((rule) => rule.id === campaign.activeRuleId)?.id ?? rules[0]!.id;
}

export function previewActiveRule(campaign: PreviewCampaign): PreviewRule | null {
  const id = previewActiveRuleId(campaign);
  return previewRuleList(campaign).find((rule) => rule.id === id) ?? null;
}

function syncMirror(campaign: PreviewCampaign, rules: PreviewRule[], activeRuleId: string): PreviewCampaign {
  const active = rules.find((rule) => rule.id === activeRuleId) ?? rules[0];
  const mirror = active
    ? { condition: active.condition, rewards: active.rewards }
    : { condition: previewNewGroup(`g-${campaign.id}`), rewards: [] as PreviewReward[] };
  return { ...campaign, rules, activeRuleId: active?.id ?? "", condition: mirror.condition, rewards: mirror.rewards };
}

export function previewSetActiveRule(campaign: PreviewCampaign, ruleId: string): PreviewCampaign {
  if (previewIsLegacyRuleModel(campaign)) return campaign;
  const rules = campaign.rules ?? [];
  if (!rules.some((rule) => rule.id === ruleId)) return campaign;
  return syncMirror(campaign, rules, ruleId);
}

export function previewUpdateActiveRule(
  campaign: PreviewCampaign,
  patch: Partial<Pick<PreviewRule, "condition" | "rewards" | "name" | "itemScope">>,
): PreviewCampaign {
  if (previewIsLegacyRuleModel(campaign)) {
    return {
      ...campaign,
      ...(patch.condition ? { condition: patch.condition } : {}),
      ...(patch.rewards ? { rewards: patch.rewards } : {}),
    };
  }
  const activeId = previewActiveRuleId(campaign);
  const rules = (campaign.rules ?? []).map((rule) => rule.id === activeId ? { ...rule, ...patch } : rule);
  return syncMirror(campaign, rules, activeId);
}

export function previewAddRule(campaign: PreviewCampaign, ruleId: string, name: string): PreviewCampaign {
  if (previewIsLegacyRuleModel(campaign)) return campaign;
  const existing = campaign.rules ?? [];
  if (existing.some((rule) => rule.id === ruleId)) return campaign;
  const rule: PreviewRule = {
    id: ruleId, name, condition: previewNewGroup(`g-${ruleId}`), rewards: [], itemScope: previewEmptyItemScope(),
  };
  return syncMirror(campaign, [...existing, rule], ruleId);
}

export function previewRenameRule(campaign: PreviewCampaign, ruleId: string, name: string): PreviewCampaign {
  if (previewIsLegacyRuleModel(campaign)) return campaign;
  const rules = (campaign.rules ?? []).map((rule) => rule.id === ruleId ? { ...rule, name } : rule);
  return syncMirror(campaign, rules, previewActiveRuleId(campaign));
}

/** Duplicate one independent rule: new RuleId, new benefit IDs, remapped per-benefit funding overrides. */
export function previewDuplicateRule(campaign: PreviewCampaign, ruleId: string, newRuleId: string, name?: string): PreviewCampaign {
  if (previewIsLegacyRuleModel(campaign)) return campaign;
  const existing = campaign.rules ?? [];
  const source = existing.find((rule) => rule.id === ruleId);
  if (!source || existing.some((rule) => rule.id === newRuleId)) return campaign;
  const idMap: Record<string, string> = {};
  const rewards = source.rewards.map((reward, index) => {
    const nextId = `${newRuleId}-b${index + 1}`;
    idMap[reward.id] = nextId;
    return { ...previewCloneReward(reward), id: nextId };
  });
  const funding = { ...(campaign.benefitFunding ?? {}) };
  for (const [oldId, nextId] of Object.entries(idMap)) {
    if (funding[oldId]) funding[nextId] = structuredClone(funding[oldId]!);
  }
  const copy: PreviewRule = {
    id: newRuleId,
    name: name ?? (source.name ? `${source.name} (copy)` : `${newRuleId}`),
    condition: previewCloneCondition(source.condition),
    rewards,
    itemScope: source.itemScope ? structuredClone(source.itemScope) : previewEmptyItemScope(),
  };
  const benefitFundingV2 = { ...(campaign.benefitFundingV2 ?? {}) };
  for (const [oldId, nextId] of Object.entries(idMap)) {
    if (campaign.benefitFundingV2?.[oldId]) benefitFundingV2[nextId] = structuredClone(campaign.benefitFundingV2[oldId]!);
  }
  const next = syncMirror(campaign, [...existing, copy], newRuleId);
  return {
    ...next,
    benefitFunding: funding,
    benefitFundingV2: Object.keys(benefitFundingV2).length ? benefitFundingV2 : undefined,
    // Cloned benefit caps follow their new benefit IDs; the copy keeps an independent cap set.
    limitsV2: previewPruneLimitsV2(campaign.limitsV2, previewRuleList(next).flatMap((rule) => rule.rewards), idMap),
  };
}

/** Delete a rule: only its own benefits and funding overrides are removed; mirror remains consistent. */
export function previewDeleteRule(campaign: PreviewCampaign, ruleId: string): PreviewCampaign {
  if (previewIsLegacyRuleModel(campaign)) return campaign;
  const existing = campaign.rules ?? [];
  const target = existing.find((rule) => rule.id === ruleId);
  if (!target) return campaign;
  const rules = existing.filter((rule) => rule.id !== ruleId);
  const funding = { ...(campaign.benefitFunding ?? {}) };
  for (const reward of target.rewards) delete funding[reward.id];
  const nextActive = previewActiveRuleId(campaign) === ruleId ? (rules[0]?.id ?? "") : previewActiveRuleId(campaign);
  const next = syncMirror(campaign, rules, nextActive);
  const remaining = previewRuleList(next).flatMap((rule) => rule.rewards);
  return {
    ...next,
    benefitFunding: funding,
    benefitFundingV2: previewPruneFundingV2(campaign.benefitFundingV2, remaining.map((reward) => reward.id)),
    // Caps/tier caps on a deleted rule's benefits never leak to another benefit.
    limitsV2: previewPruneLimitsV2(campaign.limitsV2, remaining),
  };
}

/** Duplicate-campaign support: new RuleIds + benefit IDs for every rule; funding remapped by returned idMap. */
export function previewCloneRulesForCampaign(campaign: PreviewCampaign, newCampaignId: string): { rules: PreviewRule[]; idMap: Record<string, string> } {
  const idMap: Record<string, string> = {};
  const rules: PreviewRule[] = previewRuleList(campaign).map((rule, ruleIndex) => {
    const nextRuleId = `${newCampaignId}-r${ruleIndex + 1}`;
    const rewards = rule.rewards.map((reward, index) => {
      const nextId = `${nextRuleId}-b${index + 1}`;
      idMap[reward.id] = nextId;
      return { ...previewCloneReward(reward), id: nextId };
    });
    return {
      id: nextRuleId,
      name: rule.name,
      condition: previewCloneCondition(rule.condition),
      rewards,
      itemScope: rule.itemScope ? structuredClone(rule.itemScope) : previewEmptyItemScope(),
    };
  });
  return { rules, idMap };
}

export function previewCampaignWithClonedRules(campaign: PreviewCampaign, newCampaignId: string): PreviewCampaign {
  if (previewIsLegacyRuleModel(campaign)) return campaign;
  const { rules, idMap } = previewCloneRulesForCampaign(campaign, newCampaignId);
  const funding = { ...(campaign.benefitFunding ?? {}) };
  const nextFunding: Record<string, typeof funding[string]> = {};
  for (const [oldId, plan] of Object.entries(funding)) {
    const mapped = idMap[oldId];
    if (mapped) nextFunding[mapped] = structuredClone(plan);
  }
  const activeIndex = Math.max(0, (campaign.rules ?? []).findIndex((rule) => rule.id === previewActiveRuleId(campaign)));
  const activeId = rules[activeIndex]?.id ?? rules[0]?.id ?? "";
  const next = syncMirror(campaign, rules, activeId);
  const remaining = rules.flatMap((rule) => rule.rewards);
  return {
    ...next,
    benefitFunding: nextFunding,
    benefitFundingV2: previewPruneFundingV2(campaign.benefitFundingV2, remaining.map((reward) => reward.id), idMap),
    // Independent copy: benefit/tier caps are remapped to the new benefit IDs.
    limitsV2: previewPruneLimitsV2(campaign.limitsV2, remaining, idMap),
    scope: campaign.scope ? structuredClone(campaign.scope) : previewEmptyScope(),
  };
}

export function previewRuleDisplayName(rule: PreviewRule): string {
  return rule.name?.trim() ? rule.name : rule.id;
}

/** Legacy item predicates preserved inside a campaign-level condition tree (read-only in Items for legacy rules). */
export function previewLegacyItemPredicates(condition: PreviewConditionNode): PreviewPredicate[] {
  const found: PreviewPredicate[] = [];
  const visit = (node: PreviewConditionNode) => {
    if (node.kind === "group") { node.children.forEach(visit); return; }
    if (previewConditionIsItemPredicate(node)) found.push(node);
  };
  visit(condition);
  return found;
}

export function previewLegacyItemScope(scope: PreviewItemScope | undefined): PreviewItemScope {
  return scope ?? previewEmptyItemScope();
}

/** Canonical unit SetPrice reward of a rule (no historical per-Offer rows). */
export function previewUnitSetPrice(rule: Pick<PreviewRule, "rewards">): Extract<PreviewReward, { kind: "line-target-price" }> | null {
  const reward = rule.rewards.find((row): row is Extract<PreviewReward, { kind: "line-target-price" }> => row.kind === "line-target-price");
  if (!reward) return null;
  return (reward.design?.offerPrices?.length ?? 0) === 0 ? reward : null;
}

export function previewNextRuleId(campaign: PreviewCampaign): string {
  const ids = new Set((campaign.rules ?? []).map((rule) => rule.id));
  let index = (campaign.rules ?? []).length + 1;
  let id = `${campaign.id}-r${index}`;
  while (ids.has(id)) { index += 1; id = `${campaign.id}-r${index}`; }
  return id;
}
