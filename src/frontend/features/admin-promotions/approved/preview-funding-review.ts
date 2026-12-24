/**
 * Financial review gate for the approved promotion campaign.
 * Consent is a separate subsequent phase: requiring acceptance before review would prevent the first
 * invitation from ever being registered. Extracted from the presentation screen to keep each module
 * within the source-size boundary (AQ-07); the gate logic itself is unchanged.
 */
import { legacyApprovedCatalog } from "./catalog.ts";
import type { PreviewCampaign } from "./preview-model-campaign.ts";
import type { PreviewEdition } from "./preview-model-final-preview.ts";
import {
  previewCampaignFundingBlocker, previewEffectiveFunding, previewFundingContextOf, previewGiftRowsBlocking,
  previewGiftValuationRows,
} from "./preview-funding-model.ts";
import { previewGiftValuationInputs } from "./preview-model-participation.ts";
import type { promotionPreviewMessagesFor } from "../../../lib/i18n/promotion-preview-messages.ts";

type CentralMessages = ReturnType<typeof promotionPreviewMessagesFor>;

export function fundingReviewErrors(
  campaign: PreviewCampaign, edition: PreviewEdition, pm: CentralMessages, operationalPartners?: boolean, catalog = legacyApprovedCatalog(),
): string[] {
  const blockers: string[] = [];
  const fundingContext = previewFundingContextOf(edition, campaign.ownerSellerId ?? null, false, operationalPartners);
  if (previewCampaignFundingBlocker(campaign, fundingContext)) blockers.push(pm.fundingTabInvalid);
  if (Array.isArray(campaign.rules)) {
    for (const rule of campaign.rules) {
      for (const reward of rule.rewards) {
        const inputs = previewGiftValuationInputs(reward, catalog);
        if (inputs.length === 0) continue;
        const validation = previewEffectiveFunding(
          { fundingPlanV2: campaign.fundingPlanV2, benefitFundingV2: campaign.benefitFundingV2, benefitId: reward.id },
          fundingContext,
          reward.funding,
        );
        const rows = previewGiftValuationRows(inputs, validation.ok ? validation.split : null, reward.design, {
          marketplaceEditable: false,
          currency: campaign.currencyCode ?? null,
        });
        if (previewGiftRowsBlocking(rows)) blockers.push(`${pm.fundingTabGiftBlocked} (${pm.fundingPerBenefitTitle})`);
      }
    }
  }
  return [...new Set(blockers)];
}
