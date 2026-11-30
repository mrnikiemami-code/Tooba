/**
 * TOOBA-PROMOTION-P0 — تست مدل نابِ پیش‌نمایش.
 *
 * اجرا: node --experimental-strip-types --test …/preview-model.test.ts
 * هیچ DOM، هیچ شبکه و هیچ ذخیره‌سازی لازم نیست؛ فقط قراردادهای مدل، تخصیص پول، درخت شرط،
 * شبیه‌سازی قطعی، الگوهای ۳۵‌گانه و برابری واژه‌نامه سنجیده می‌شود.
 */

import assert from "node:assert/strict";
import fs from "node:fs";
import path from "node:path";
import test from "node:test";
import { fileURLToPath } from "node:url";

import {
  PREVIEW_CAMPAIGN_STATUSES,
  PREVIEW_FACT_FIELDS,
  PREVIEW_FUNDING_FULL_BPS,
  PREVIEW_PATTERNS,
  PREVIEW_REJECTION_REASONS,
  PREVIEW_REWARD_KINDS,
  PREVIEW_STACKING_POLICIES,
  PREVIEW_TREE_MAX_DEPTH,
  previewAddChild,
  previewAllocate,
  previewApplyRate,
  previewCartFacts,
  previewCartSubtotal,
  previewCloneCampaign,
  previewComputeReward,
  previewDirection,
  previewEvaluatePredicate,
  previewEvaluateTree,
  previewFindNode,
  previewFundingIsValid,
  previewLineTotal,
  previewNewGroup,
  previewNewPredicate,
  previewRemoveNode,
  previewRoundMinor,
  previewSimulate,
  previewSimulationIsConsistent,
  previewSplitFunding,
  previewTextFor,
  previewTreeIssues,
  previewTreeStats,
  previewUnwrapNode,
  previewWrapNode,
  type PreviewCampaign,
  type PreviewConditionNode,
  type PreviewReward,
} from "./preview-model.ts";
import {
  PREVIEW_CAMPAIGNS,
  PREVIEW_CARTS,
  PREVIEW_FIELD_OPTIONS,
  PREVIEW_OFFERS,
  PREVIEW_TEMPLATE_CONFIGS,
  previewCart,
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

const here = path.dirname(fileURLToPath(import.meta.url));

const campaignById = (id: string): PreviewCampaign => {
  const found = PREVIEW_CAMPAIGNS.find((campaign) => campaign.id === id);
  assert.ok(found, `campaign ${id} must exist`);
  return found;
};

const rewardById = (campaign: PreviewCampaign, id: string): PreviewReward => {
  const found = campaign.rewards.find((reward) => reward.id === id);
  assert.ok(found, `reward ${id} must exist on ${campaign.id}`);
  return found;
};

/* ————————————————————— درخت شرط ————————————————————— */

test("TREE: add, nest, unwrap and remove keep a single typed root", () => {
  const root = previewNewGroup("g-root", "all", [previewNewPredicate("offerId", "p-1")]);
  const nested = previewAddChild(root, "g-root", previewNewGroup("g-2", "any"));
  assert.equal(previewTreeStats(nested).groupCount, 2);

  const wrapped = previewWrapNode(nested, "p-1", "not", "g-not");
  const notGroup = previewFindNode(wrapped, "g-not");
  assert.ok(notGroup && notGroup.kind === "group");
  assert.equal(notGroup.operator, "not");
  assert.equal(notGroup.children.length, 1);

  const unwrapped = previewUnwrapNode(wrapped, "g-not");
  assert.equal(previewFindNode(unwrapped, "g-not"), null);
  assert.ok(previewFindNode(unwrapped, "p-1"));

  const removed = previewRemoveNode(unwrapped, "p-1");
  assert.equal(previewFindNode(removed, "p-1"), null);
  // ریشه هرگز حذف نمی‌شود.
  assert.equal(previewRemoveNode(removed, "g-root").id, "g-root");
});

test("TREE: empty group, NOT arity, depth and node limits are reported as codes", () => {
  const empty = previewNewGroup("g-empty", "all", []);
  assert.deepEqual(previewTreeIssues(empty).map((issue) => issue.code), ["empty-group"]);

  const notTwo = previewNewGroup("g-not", "not", [
    previewNewPredicate("offerId", "a"),
    previewNewPredicate("brandId", "b"),
  ]);
  assert.ok(previewTreeIssues(notTwo).some((issue) => issue.code === "not-arity"));

  let deep: PreviewConditionNode = previewNewPredicate("offerId", "leaf");
  for (let index = 0; index < PREVIEW_TREE_MAX_DEPTH; index += 1) {
    deep = previewNewGroup(`g-${index}`, "all", [deep]);
  }
  assert.ok(previewTreeIssues(deep).some((issue) => issue.code === "depth-exceeded"));
});

test("TREE: evaluation is All / Any / Not over the same facts", () => {
  const cart = previewCart("cart-single");
  const facts = previewCartFacts(cart, null);
  const offer = previewNewPredicate("offerId", "p-offer");
  offer.value = { kind: "set", values: ["offer-1"] };
  const brand = previewNewPredicate("brandId", "p-brand");
  brand.value = { kind: "set", values: ["brand-z"] };

  assert.equal(previewEvaluatePredicate(offer, facts), true);
  assert.equal(previewEvaluatePredicate(brand, facts), false);
  assert.equal(previewEvaluateTree(previewNewGroup("g", "all", [offer, brand]), facts).matched, false);
  assert.equal(previewEvaluateTree(previewNewGroup("g", "any", [offer, brand]), facts).matched, true);
  assert.equal(previewEvaluateTree(previewNewGroup("g", "not", [brand]), facts).matched, true);
  // گروه خالی هرگز به‌طور تصادفی تخفیف نمی‌دهد.
  assert.equal(previewEvaluateTree(previewNewGroup("g", "all", []), facts).matched, false);
});

test("TREE: numeric and enum predicates read the composed cart facts", () => {
  const cart = previewCart("cart-basket");
  const facts = previewCartFacts(cart, "tooba15");
  const subtotal = previewNewPredicate("cartSubtotal", "n-1");
  subtotal.value = { kind: "number", from: 10_000_000, to: null };
  assert.equal(previewEvaluatePredicate(subtotal, facts), true);

  const between = previewNewPredicate("quantity", "n-2");
  between.operator = "between";
  between.value = { kind: "number", from: 100, to: 200 };
  assert.equal(previewEvaluatePredicate(between, facts), false);

  const channel = previewNewPredicate("salesChannel", "e-1");
  channel.value = { kind: "enum", value: "app" };
  assert.equal(previewEvaluatePredicate(channel, facts), true);
  assert.deepEqual(facts.couponCodes, ["TOOBA15"]);
});

/* ————————————————————— پول و تأمین ————————————————————— */

test("MONEY: rounding is half-away-from-zero and allocation never loses a unit", () => {
  assert.equal(previewRoundMinor(10.5), 11);
  assert.equal(previewRoundMinor(-10.5), -11);
  assert.equal(previewApplyRate(4_900_000, 2000), 980_000);

  const uneven = previewAllocate(100, [1, 1, 1]);
  assert.equal(uneven.reduce((sum, value) => sum + value, 0), 100);
  assert.deepEqual(uneven, [34, 33, 33]);

  const empty = previewAllocate(500, [0, 0]);
  assert.deepEqual(empty, [0, 0]);
});

test("FUNDING: split sums to the benefit and rejects non-100% ratios", () => {
  const split = { platformBps: 6000, sellerBps: 4000, partnerBps: 0 };
  assert.equal(previewFundingIsValid(split), true);
  const funded = previewSplitFunding(1_000_001, split);
  assert.equal(funded.platformMinor + funded.sellerMinor + funded.partnerMinor, 1_000_001);

  assert.equal(previewFundingIsValid({ platformBps: 5000, sellerBps: 4000, partnerBps: 0 }), false);
  assert.equal(previewFundingIsValid({ platformBps: 12000, sellerBps: 0, partnerBps: 0 }), false);
  assert.equal(previewFundingIsValid({ platformBps: 10000, sellerBps: 0, partnerBps: 0 }), true);
  assert.equal(PREVIEW_FUNDING_FULL_BPS, 10000);
});

test("REWARD: capped percentage stops at the cap and allocates over target lines", () => {
  const cart = previewCart("cart-single");
  const campaign = campaignById("campaign-offer-20");
  const outcome = previewComputeReward(rewardById(campaign, "r-1"), {
    lines: cart.lines,
    cartSubtotalMinor: previewCartSubtotal(cart),
    shippingCostMinor: cart.shippingCostMinor,
    facts: previewCartFacts(cart, null),
  });
  assert.equal(outcome.benefitMinor, 980_000);
  assert.equal(outcome.affectsPayable, true);
  assert.equal(outcome.lineAllocations.reduce((sum, row) => sum + row.amountMinor, 0), outcome.benefitMinor);

  // با سقف کوچک‌تر، مزیت روی سقف متوقف می‌شود و همان شاهد ثبت می‌شود.
  const capped = { ...rewardById(campaign, "r-1"), capMinor: 500_000 } as PreviewReward;
  const cappedOutcome = previewComputeReward(capped, {
    lines: cart.lines,
    cartSubtotalMinor: previewCartSubtotal(cart),
    shippingCostMinor: cart.shippingCostMinor,
    facts: previewCartFacts(cart, null),
  });
  assert.equal(cappedOutcome.benefitMinor, 500_000);
  assert.ok(cappedOutcome.evidence.includes("cap-applied"));
  assert.equal(cappedOutcome.funding.platformMinor, 500_000);
});

test("REWARD: spend tiers pick the highest matching tier and gift lines stay non-payable", () => {
  const cart = previewCart("cart-basket");
  const tierCampaign = campaignById("campaign-spend-tier");
  const context = {
    lines: cart.lines,
    cartSubtotalMinor: previewCartSubtotal(cart),
    shippingCostMinor: cart.shippingCostMinor,
    facts: previewCartFacts(cart, null),
  };
  const tierOutcome = previewComputeReward(rewardById(tierCampaign, "r-1"), context);
  // ۸٪ از ۱۳٫۸ میلیون = ۱٫۱۰۴ میلیون (پلهٔ دوم، نه جمع دو پله).
  assert.equal(previewCartSubtotal(cart), 13_800_000);
  assert.equal(tierOutcome.benefitMinor, 1_104_000);
  assert.ok(tierOutcome.evidence.includes("tier:t-2"));

  const flash = campaignById("campaign-flash-bogo");
  const gift = previewComputeReward(rewardById(flash, "r-1"), context);
  assert.equal(gift.kind, "gift-line");
  assert.equal(gift.affectsPayable, false);
  assert.ok(gift.evidence.includes("gift-line"));
});

test("REWARD: shipping free benefit equals the cart shipping cost only for targeted methods", () => {
  const cart = previewCart("cart-single");
  const campaign = campaignById("campaign-free-shipping");
  const reward = rewardById(campaign, "r-1");
  const outcome = previewComputeReward(reward, {
    lines: cart.lines,
    cartSubtotalMinor: previewCartSubtotal(cart),
    shippingCostMinor: cart.shippingCostMinor,
    facts: previewCartFacts(cart, null),
  });
  assert.equal(outcome.benefitMinor, cart.shippingCostMinor);
});

/* ————————————————————— شبیه‌سازی ————————————————————— */

test("SIM: cart-basket fires stacked campaigns and rejects with explicit reasons", () => {
  const cart = previewCart("cart-basket");
  const result = previewSimulate({ campaigns: PREVIEW_CAMPAIGNS, cart, couponCode: null });

  assert.ok(previewSimulationIsConsistent(result));
  assert.equal(result.order.subtotalMinor, previewCartSubtotal(cart));
  assert.equal(result.fired.length, 3, "offer-20, digital-10 and spend-tier must fire");
  const reasons = result.rejected.map((row) => row.reason);
  assert.ok(reasons.includes("exclusive-lost"), "free shipping loses the cart-level group");
  assert.ok(reasons.includes("condition-not-met"), "seller-scoped digital campaign does not match");
  assert.ok(reasons.includes("not-active"), "scheduled/draft/expired campaigns are rejected");
  assert.equal(result.fired.length + result.rejected.length, PREVIEW_CAMPAIGNS.length);

  const spend = result.fired.find((row) => row.campaignId === "campaign-spend-tier");
  assert.ok(spend);
  assert.equal(spend.funding.platformMinor + spend.funding.sellerMinor + spend.funding.partnerMinor, spend.benefitMinor);
});

test("SIM: coupon + nearly exhausted budget trims the benefit and says so", () => {
  const cart = previewCart("cart-basket");
  const result = previewSimulate({ campaigns: PREVIEW_CAMPAIGNS, cart, couponCode: "TOOBA15" });
  const coupon = result.fired.find((row) => row.campaignId === "campaign-coupon-15");
  assert.ok(coupon, "coupon campaign must fire once the code is present");
  // سقف بودجه فقط ۱۰۰٬۰۰۰ ریال باقی گذاشته است.
  assert.equal(coupon.benefitMinor, 100_000);
  assert.ok(coupon.evidence.includes("budget-partial"));
  assert.ok(previewSimulationIsConsistent(result));
});

test("SIM: an exact tie inside an exclusive group fails closed for both candidates", () => {
  const cart = previewCart("cart-b2b");
  const result = previewSimulate({ campaigns: PREVIEW_CAMPAIGNS, cart, couponCode: null });
  const closed = result.rejected.filter((row) => row.reason === "conflict-fail-closed").map((row) => row.campaignId);
  assert.deepEqual(closed.sort(), ["campaign-free-shipping", "campaign-spend-tier"]);
  // در تساوی، هیچ‌کدام اعمال نمی‌شود؛ کمپین‌های دیگر هم شرط یا وضعیت را پاس نمی‌کنند.
  assert.equal(result.fired.length, 0);
  assert.equal(result.order.payableMinor, result.order.subtotalMinor + result.order.shippingBaseMinor);
  assert.ok(previewSimulationIsConsistent(result));
});

test("SIM: exhausted and capped campaigns are rejected before any money moves", () => {
  const cart = previewCart("cart-single");
  const capped = previewCloneCampaign(campaignById("campaign-offer-20"));
  capped.limits.totalRedemptionsCap = 10;
  capped.limits.usedTotal = 10;
  const result = previewSimulate({ campaigns: [capped], cart, couponCode: null });
  assert.deepEqual(result.rejected.map((row) => row.reason), ["total-limit"]);
  assert.equal(result.fired.length, 0);
  assert.ok(previewSimulationIsConsistent(result));

  const outOfWindow = previewCloneCampaign(campaignById("campaign-spend-tier"));
  outOfWindow.validTo = "2026-01-01T00:00:00Z";
  const stale = previewSimulate({ campaigns: [outOfWindow], cart: previewCart("cart-basket"), couponCode: null });
  assert.deepEqual(stale.rejected.map((row) => row.reason), ["outside-validity"]);
});

test("SIM: identical inputs produce an identical reward set (determinism)", () => {
  const cart = previewCart("cart-basket");
  const first = previewSimulate({ campaigns: PREVIEW_CAMPAIGNS, cart, couponCode: "TOOBA15" });
  const second = previewSimulate({ campaigns: PREVIEW_CAMPAIGNS, cart, couponCode: "TOOBA15" });
  assert.deepEqual(first, second);
});

/* ————————————————————— الگوها و fixture ————————————————————— */

test("TEMPLATES: all 35 pattern ids are present, unique and carry a start config", () => {
  assert.equal(PREVIEW_PATTERNS.length, 35);
  assert.equal(new Set(PREVIEW_PATTERNS.map((pattern) => pattern.id)).size, 35);
  for (let index = 1; index <= 35; index += 1) {
    const id = `P0-${String(index).padStart(2, "0")}`;
    const pattern = PREVIEW_PATTERNS.find((row) => row.id === id);
    assert.ok(pattern, `${id} must be in the catalog`);
    assert.ok(pattern.titles["lang-fa"]?.trim() && pattern.titles["lang-en"]?.trim(), `${id} needs both titles`);
    const config = PREVIEW_TEMPLATE_CONFIGS[id];
    assert.ok(config, `${id} needs a starting configuration`);
    assert.ok(config.rewards.length >= 1, `${id} needs at least one reward`);
    assert.deepEqual(previewTreeIssues(config.condition), [], `${id} condition must be publishable`);
    for (const reward of config.rewards) assert.ok(previewFundingIsValid(reward.funding), `${id} funding must sum to 100%`);
  }
});

test("TEMPLATES: seeding a campaign keeps the pattern id and isolates it from the fixture", () => {
  const seeded = previewTemplateSeed("P0-32", "campaign-from-template");
  assert.ok(seeded);
  assert.equal(seeded.patternId, "P0-32");
  assert.equal(seeded.status, "draft");
  (seeded.names as Record<string, string>)["lang-fa"] = "changed";
  assert.notEqual(PREVIEW_PATTERNS.find((row) => row.id === "P0-32")!.titles["lang-fa"], "changed");
});

test("FIXTURES: carts and campaigns reference real offers and patterns", () => {
  const offerIds = new Set(PREVIEW_OFFERS.map((offer) => offer.id));
  for (const cart of PREVIEW_CARTS) {
    assert.ok(cart.lines.length > 0);
    for (const line of cart.lines) {
      assert.ok(offerIds.has(line.offerId), `${cart.id}/${line.id} must point at a fixture offer`);
      assert.ok(line.quantity > 0 && line.unitPriceMinor > 0);
    }
    assert.equal(previewCartSubtotal(cart), cart.lines.reduce((sum, line) => sum + previewLineTotal(line), 0));
  }
  for (const campaign of PREVIEW_CAMPAIGNS) {
    assert.ok(PREVIEW_PATTERNS.some((pattern) => pattern.id === campaign.patternId), `${campaign.id} pattern`);
    assert.deepEqual(previewTreeIssues(campaign.condition), [], `${campaign.id} condition`);
    for (const reward of campaign.rewards) assert.ok(previewFundingIsValid(reward.funding), `${campaign.id} funding`);
  }
});

test("FIXTURES: every selectable value has a localized label in both languages", () => {
  for (const [field, options] of Object.entries(PREVIEW_FIELD_OPTIONS)) {
    assert.ok(options && options.length > 0, `${field} needs options`);
    for (const option of options) {
      assert.ok(option.labels["lang-fa"]?.trim(), `${field}/${option.id} needs fa`);
      assert.ok(option.labels["lang-en"]?.trim(), `${field}/${option.id} needs en`);
    }
  }
});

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
  assert.equal(previewRewardKindLabel("gift-line", "fa"), "خط هدیه");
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
