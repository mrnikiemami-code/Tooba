import type { CampaignContractSaveInput } from "./campaign-contract-api.ts";
import type { CampaignConditionReplacementNode } from "./campaign-condition-api.ts";
import type { CampaignCustomerSide, CampaignCustomerTreeDefinition } from "./campaign-customer-tree-api.ts";
import type { campaignCustomerMatchingQuery } from "./campaign-customer-selection-api.ts";

export type CampaignWorkspaceOpenedCustomerSet = {
  side: CampaignCustomerSide; criterionId: string; selectionSetId: string | null; setRevision: number; memberCount: number;
};
export type CampaignWorkspaceMatchingSelection = {
  query: ReturnType<typeof campaignCustomerMatchingQuery>; expectedMatchingCount: number; fingerprint: string;
};
export type CampaignWorkspaceStagedSelection = {
  clear: boolean; add: readonly string[]; remove: readonly string[]; matching?: CampaignWorkspaceMatchingSelection;
};
export type CampaignWorkspaceCustomerSelection = {
  side: CampaignCustomerSide; criterionId: string; preserve: boolean; customerIds: readonly string[];
  matching?: CampaignWorkspaceMatchingSelection; staged?: CampaignWorkspaceStagedSelection;
};
export type CampaignWorkspaceRuleEdit = {
  promotionId: string | null; versionId: string | null; expectedVersionRevision: number | null;
  name: string; locale: string; root: CampaignConditionReplacementNode;
};
export type CampaignWorkspaceSaveInput = CampaignContractSaveInput & {
  openedRevisionId: string | null; customerTree: CampaignCustomerTreeDefinition;
  openedCustomerSets: readonly CampaignWorkspaceOpenedCustomerSet[];
  customerSelections: readonly CampaignWorkspaceCustomerSelection[];
  rule: CampaignWorkspaceRuleEdit;
};
