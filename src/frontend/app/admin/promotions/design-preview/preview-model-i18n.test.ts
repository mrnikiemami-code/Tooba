/** TOOBA-PROMOTION-P0 — تست واژه‌نامه و مرز پیش‌نمایش. */

import assert from "node:assert/strict";
import fs from "node:fs";
import path from "node:path";
import test from "node:test";
import { fileURLToPath } from "node:url";

import {
  PREVIEW_CAMPAIGN_STATUSES,
  PREVIEW_FACT_FIELDS,
  PREVIEW_FULL_PLATFORM_FUNDING,
  PREVIEW_FULL_SELLER_FUNDING,
  PREVIEW_FUNDING_FULL_BPS,
  PREVIEW_PATTERNS,
  PREVIEW_SHARED_FUNDING,
  PREVIEW_REJECTION_REASONS,
  PREVIEW_REWARD_KINDS,
  PREVIEW_SCALE,
  PREVIEW_STACKING_POLICIES,
  PREVIEW_TREE_MAX_DEPTH,
  PREVIEW_TREE_MAX_NODES,
  previewAddChild,
  previewAllocate,
  previewApplyRate,
  previewBoundedChoicePage,
  previewCampaignRules,
  previewCampaignScopes,
  previewCampaignTreeIsValid,
  previewCartFacts,
  previewCartSubtotal,
  previewCloneCampaign,
  previewCloneTier,
  previewComputeReward,
  previewDirection,
  previewEvaluatePredicate,
  previewEvaluateTree,
  previewFindNode,
  previewFundingIsValid,
  previewFundingMode,
  previewFundingPolicyGates,
  previewFundingRequiresAllocation,
  previewGiftMode,
  previewLineTotal,
  previewNewGroup,
  previewNewPredicate,
  previewNewTierRow,
  previewRemoveNode,
  previewRepeatMultiplier,
  previewRevisionSnapshot,
  previewRewardBenefit,
  previewRoundMinor,
  previewBenefitFamily,
  PREVIEW_BENEFIT_FAMILIES,
  previewScopeFromSelector,
  previewScopeIsDynamic,
  previewScopeLines,
  previewScopeModeOf,
  previewSelectLines,
  previewSimulate,
  previewSimulationIsConsistent,
  previewSplitFunding,
  previewTierBenefits,
  previewTierContains,
  previewTierForQuantity,
  previewTierMoneyMinor,
  previewMarginalMoneyMinor,
  previewTierOverlaps,
  previewLineFactsOf,
  previewNeutralFacts,
  previewTextFor,
  previewTreeIssues,
  previewTreeStats,
  previewUnwrapNode,
  previewWrapNode,
  type PreviewCampaign,
  type PreviewConditionNode,
  type PreviewFundingSplit,
  type PreviewLineSelector,
  type PreviewReward,
  type PreviewTierRow,
} from "./preview-model.ts";
import {
  PREVIEW_CAMPAIGNS,
  PREVIEW_CARTS,
  PREVIEW_FIELD_OPTIONS,
  PREVIEW_OFFERS,
  PREVIEW_PATTERN_DEPENDENCIES,
  PREVIEW_TEMPLATE_CONFIGS,
  previewCart,
  previewOfferChoicePage,
  previewPatternDependency,
  previewSearchChoicePage,
  previewTemplateSeed,
} from "./preview-fixtures.ts";
import {
  PREVIEW_LABEL_KEYS,
  formatPreviewMoney,
  formatPreviewPercent,
  previewEvidenceLabel,
  previewFactLabel,
  previewMessages,
  previewMessagesEn,
  previewMessagesFa,
  previewOperatorLabel,
  previewRejectionLabel,
  previewRewardKindLabel,
  previewStackingLabel,
} from "./preview-i18n.ts";

import { campaignById, fixedReward, rewardById, rewardContext, setPredicate } from "./preview-model-test-support.ts";

const here = path.dirname(fileURLToPath(import.meta.url));

/* ————————————————————— واژه‌نامه ————————————————————— */

const flattenKeys = (value: unknown, prefix = ""): string[] => {
  if (value === null || typeof value !== "object") return [prefix];
  return Object.entries(value as Record<string, unknown>).flatMap(([key, child]) =>
    flattenKeys(child, prefix ? `${prefix}.${key}` : key),
  );
};

test("I18N: fa and en have exactly the same keys and en carries no Persian text", () => {
  assert.deepEqual(flattenKeys(previewMessagesEn).sort(), flattenKeys(previewMessagesFa).sort());
  for (const [key, value] of Object.entries(previewMessagesEn)) {
    assert.ok(String(value).trim().length > 0, `${key} must not be empty`);
    assert.equal(/[\u0600-\u06FF]/.test(String(value)), false, `${key} must not contain Persian text`);
  }
  assert.equal(previewMessages("fa").navCampaigns, previewMessagesFa.navCampaigns);
});

test("I18N: every model union has a label key and both locales resolve it", () => {
  for (const status of PREVIEW_CAMPAIGN_STATUSES) assert.ok(PREVIEW_LABEL_KEYS.status[status]);
  for (const policy of PREVIEW_STACKING_POLICIES) assert.ok(PREVIEW_LABEL_KEYS.stacking[policy]);
  for (const kind of PREVIEW_REWARD_KINDS) assert.ok(PREVIEW_LABEL_KEYS.reward[kind]);
  for (const reason of PREVIEW_REJECTION_REASONS) assert.ok(PREVIEW_LABEL_KEYS.rejection[reason]);
  for (const meta of PREVIEW_FACT_FIELDS) assert.ok(PREVIEW_LABEL_KEYS.fact[meta.id]);

  assert.equal(previewFactLabel("cartSubtotal", "fa"), "مبلغ سبد");
  assert.equal(previewFactLabel("cartSubtotal", "en"), "Cart subtotal");
  assert.equal(previewOperatorLabel("between", "en"), "is between");
  assert.equal(previewRewardKindLabel("gift-line", "fa"), "کالای هدیه");
  assert.equal(previewRejectionLabel("conflict-fail-closed", "en"), "Unresolved conflict — failed closed");
  assert.equal(previewStackingLabel("group-exclusive", "fa"), "انحصاری در گروه");
});

test("I18N: money, percentage and evidence formatting follow the interface locale", () => {
  assert.equal(formatPreviewMoney(14_600_000, "fa"), `${new Intl.NumberFormat("fa-IR").format(14_600_000)} ریال`);
  assert.equal(formatPreviewMoney(14_600_000, "en"), "IRR 14,600,000");
  assert.equal(formatPreviewPercent(1500, "en"), "15%");
  assert.ok(formatPreviewPercent(1500, "fa").includes("٪"));
  assert.equal(previewEvidenceLabel("cap-applied", "en"), "Amount cap applied");
  assert.equal(previewEvidenceLabel("tier:t-2", "en"), 'Tier "t-2" selected');
  assert.equal(previewEvidenceLabel("unknown-code", "en"), "unknown-code");
});

test("I18N: direction comes from the DB registry rows, not from the locale code", () => {
  assert.equal(previewDirection("fa"), "rtl");
  assert.equal(previewDirection("en"), "ltr");
  assert.equal(previewTextFor({ "lang-fa": "فارسی", "lang-en": "" }, "lang-en"), "فارسی");
  assert.equal(previewTextFor({ "lang-fa": "فارسی", "lang-en": "English" }, "lang-en"), "English");
});

/* ————————————————————— مرز پیش‌نمایش ————————————————————— */

test("BOUNDARY: preview code performs no network, storage or business write", () => {
  const files = fs.readdirSync(here).filter((name) => /\.(ts|tsx)$/.test(name) && !name.endsWith(".test.ts"));
  const forbidden = [
    /\bfetch\s*\(/,
    /XMLHttpRequest/,
    /localStorage/,
    /sessionStorage/,
    /document\.cookie/,
    /axios/,
    /method:\s*["'](POST|PUT|PATCH|DELETE)["']/i,
  ];
  const stripComments = (source: string): string =>
    source.replace(/\/\*[\s\S]*?\*\//g, "").replace(/(^|[^:])\/\/.*$/gm, "$1");
  const violations: string[] = [];
  for (const name of files) {
    const source = stripComments(fs.readFileSync(path.join(here, name), "utf8"));
    for (const pattern of forbidden) {
      if (pattern.test(source)) violations.push(`${name} -> ${pattern}`);
    }
  }
  assert.deepEqual(violations, []);
});


test("I18N: owner-facing scope and reward labels are not internal implementation instructions", () => {
 for (const locale of ["fa","en"] as const) {
   const m=previewMessages(locale);
   assert.doesNotMatch([m.scopeSellerIds,m.scopeExcluded,m.leafValuesHint,m.targetIds].join(" "),/ویرگول|comma separated|seller ids|شناسهٔ فروشندگان/i);
 }
 assert.equal(previewRewardKindLabel("line-percentage","fa"),"تخفیف درصدی کالا");
 assert.equal(previewRewardKindLabel("gift-line","fa"),"کالای هدیه");
});
