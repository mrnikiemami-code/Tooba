import { bundleRevisionKey } from "../api/campaign-bundle-revisions.ts";
import { campaignSetPriceTargetKey, type CampaignContractDocument } from "../api/campaign-contract-api.ts";
import type { PreviewCampaign } from "../approved/preview-model-campaign.ts";

function bundleKeys(campaign: PreviewCampaign | null): string[] {
  return (campaign?.rules ?? []).flatMap(rule => (rule.itemScope?.bundleRevisions ?? []).map(bundleRevisionKey)).sort();
}

function matrixRows(document: CampaignContractDocument, benefitId: string): string[] | null {
  const benefit = document.benefits.find(row => row.benefitId === benefitId);
  if (!benefit || benefit.setPriceScopeMode !== "items") return null;
  const keys = benefit.setPriceTargets.map(campaignSetPriceTargetKey);
  if (keys.some(key => !key) || new Set(keys).size !== keys.length) return null;
  return benefit.setPriceTargets.map((row, i) => JSON.stringify([keys[i], row.targetId, row.specialPriceMinor, row.currency])).sort();
}

/** Check the independent read, not the write response; the server creates the binding. */
export function matchesOperationalBundleReadback(
  expected: PreviewCampaign, written: CampaignContractDocument,
  actual: PreviewCampaign | null, read: CampaignContractDocument | null,
): boolean {
  const keys = bundleKeys(expected);
  if (!keys.length) return true;
  if (!actual || !read || written.currency !== read.currency
      || JSON.stringify(keys) !== JSON.stringify(bundleKeys(actual))) return false;
  const matrices = written.benefits.filter(benefit => benefit.setPriceTargets.some(row => row.targetKind === "bundle"));
  if (!matrices.length) return false;
  return matrices.every(benefit => {
    const expectedRows = matrixRows(written, benefit.benefitId);
    const actualRows = matrixRows(read, benefit.benefitId);
    const binding = read.benefits.find(row => row.benefitId === benefit.benefitId)?.setPriceScopeBinding;
    return expectedRows !== null && actualRows !== null && /^[a-f0-9]{64}$/.test(binding ?? "")
      && JSON.stringify(expectedRows) === JSON.stringify(actualRows);
  });
}
