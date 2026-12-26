/**
 * Assembles the owner-approved authoring model from authoritative server reads:
 * commercial campaign + contract snapshot + rule condition trees + customer tree.
 * Pure mapping only — no transport, no fixture values, no persistence.
 */
import type { CampaignConditionRule } from "../api/campaign-condition-api.ts";
import type { CampaignCustomerTreeSnapshot } from "../api/campaign-customer-tree-api.ts";
import type { CampaignContractLifecycle, CampaignContractSnapshot } from "../api/campaign-contract-api.ts";
import type { CommercialCampaignDraft } from "../api/commercial-campaign-api.ts";
import type { PreviewCampaign, PreviewCampaignStatus, PreviewRule } from "../approved/preview-model-campaign.ts";
import { previewEmptyScope } from "../approved/preview-model-campaign.ts";
import { previewNewGroup } from "../approved/preview-model-conditions.ts";
import { previewEmptyCustomerTarget } from "../approved/preview-model-customers.ts";
import { previewEmptyItemScope } from "../approved/preview-model-item-scope.ts";
import { fromServerCustomerTree } from "./preview-customer-mapper.ts";
import { fromServerContractSnapshot, type ContractMapperIssue, type ContractReverseOptions } from "./preview-contract-mapper.ts";
import { fromServerRuleTree, type RuleTreeIssue, type RuleTreeRead } from "./preview-rule-tree-mapper.ts";

export type AssembleIssue = { code: string; detail?: string };

export type RuleTreeSnapshot = RuleTreeRead;

export type AssembledRuleInput = {
  rule: CampaignConditionRule;
  tree: RuleTreeSnapshot | null;
};

export type AssembleCampaignInput = {
  commercial: CommercialCampaignDraft;
  contract: CampaignContractSnapshot;
  rules: readonly AssembledRuleInput[];
  customerTree?: CampaignCustomerTreeSnapshot | null;
  /** Stable actor/owner context retained in hydrated customer selection references. */
  actorKey?: string;
  ownerKey?: string;
  reverse?: ContractReverseOptions;
  labelOf?: (id: string) => string;
};

export type AssembledCampaign = {
  campaign: PreviewCampaign;
  issues: AssembleIssue[];
};

export function previewStatusOfLifecycle(lifecycle: CampaignContractLifecycle): PreviewCampaignStatus {
  if (lifecycle === "draft") return "draft";
  if (lifecycle === "confirmed" || lifecycle === "published") return "scheduled";
  if (lifecycle === "active") return "active";
  return "expired";
}

/** Server contract + rule trees assembled into the approved campaign authoring model. */
export function assembleOperationalCampaign(input: AssembleCampaignInput): AssembledCampaign {
  const { commercial, contract } = input;
  const issues: AssembleIssue[] = [];
  const ownerSellerId = input.reverse?.ownerSellerId !== undefined
    ? input.reverse.ownerSellerId
    : contract.sellerPartyId ?? commercial.sellerPartyId ?? null;
  const reversed = fromServerContractSnapshot(contract, { ...input.reverse, ownerSellerId });
  issues.push(...reversed.issues.map((issue: ContractMapperIssue) => ({ code: issue.code, detail: issue.detail })));

  const rules: PreviewRule[] = [];
  for (const entry of input.rules) {
    let condition = previewNewGroup(`g-${entry.rule.promotionId}`);
    let itemScope = previewEmptyItemScope();
    if (entry.tree) {
      const mapped = fromServerRuleTree({
        root: entry.tree.root,
        children: entry.tree.children,
        members: entry.tree.members,
        labelOf: entry.tree.labelOf ?? input.labelOf ?? input.reverse?.offerLabelOf,
      });
      condition = mapped.condition.kind === "group"
        ? mapped.condition
        : previewNewGroup(`g-${entry.rule.promotionId}`, "all", [mapped.condition]);
      itemScope = mapped.itemScope;
      issues.push(...mapped.issues.map((issue: RuleTreeIssue) => ({ code: issue.code, detail: issue.nodeId })));
    }
    rules.push({
      id: entry.rule.promotionId,
      name: entry.rule.name,
      condition,
      rewards: [],
      itemScope,
    });
  }
  if (rules.length === 0) {
    rules.push({
      id: "campaign-rule",
      name: "",
      condition: previewNewGroup("condition-root", "all", []),
      rewards: [],
      itemScope: previewEmptyItemScope(),
    });
  }
  rules[0] = { ...rules[0]!, rewards: reversed.rewards };
  const active = rules[0]!;

  const targetCustomers = input.customerTree
    ? fromServerCustomerTree(input.customerTree.definition, {
        committed: input.customerTree.committed,
        campaignId: commercial.campaignId,
        campaignRevision: contract.campaignRevision,
        actorKey: input.actorKey,
        ownerKey: input.ownerKey,
      })
    : previewEmptyCustomerTarget();

  const campaign: PreviewCampaign = {
    id: commercial.campaignId,
    version: contract.campaignRevision,
    names: reversed.names,
    patternId: "P01",
    description: reversed.description,
    currencyCode: reversed.currencyCode,
    ownerSellerId: reversed.ownerSellerId,
    status: previewStatusOfLifecycle(contract.lifecycle),
    validFrom: reversed.validFrom,
    validTo: reversed.validTo,
    condition: active.condition,
    rules,
    activeRuleId: active.id,
    rewards: active.rewards,
    stacking: "stackable",
    priority: 0,
    exclusiveGroup: null,
    limits: reversed.limits,
    combinableWithCampaigns: reversed.combinableWithCampaigns,
    allowSellerGiftReplacement: reversed.allowSellerGiftReplacement,
    ...(reversed.fundingPlanV2 ? { fundingPlanV2: reversed.fundingPlanV2 } : {}),
    giftCommitments: contract.giftCommitments ?? [],
    benefitFundingV2: reversed.benefitFundingV2,
    limitsV2: reversed.limitsV2,
    claimPolicy: reversed.claimPolicy,
    couponCode: reversed.couponCode,
    ...(reversed.participationDeadline ? { participation: { responseDeadline: reversed.participationDeadline } } : {}),
    scope: previewEmptyScope(),
    targetCustomers,
    authoringSource: reversed.authoringSource,
    contractName: reversed.contractName,
    authoringBlockers: issues.map(issue => issue.detail === undefined ? { code: issue.code } : { code: issue.code, detail: issue.detail }),
  };
  return { campaign, issues };
}
