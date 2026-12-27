import type { SellerParticipationBenefit } from "./seller-participation-benefit-types.ts";

export type SellerParticipationBundleKey = { bundleId: string; bundleRevision: number };

export interface SellerParticipationInboxRow {
  requestId: string;
  campaignId: string;
  campaignName: string;
  effectiveFrom: string;
  effectiveTo: string | null;
  responseDeadline: string;
  status: string;
  roles: string[];
  createdAt: string;
  respondedAt: string | null;
}

export interface SellerParticipationInboxPage {
  rows: SellerParticipationInboxRow[];
  totalCount: number;
  page: number;
  pageSize: number;
}

export interface SellerParticipationFundingAllocation {
  allocationId: string;
  partyType: string;
  partyId: string | null;
  shareBps: number | null;
}

export interface SellerParticipationFundingPlan {
  planId: string;
  planScope: string;
  benefitId: string | null;
  mode: string;
  allocations: SellerParticipationFundingAllocation[];
}

export interface SellerParticipationFunderLimit {
  limitId: string;
  funderKind: string;
  partyId: string | null;
  capMinor: number | null;
}

export interface SellerParticipationLimits {
  budgetMode: string;
  budgetCapMinor: number | null;
  maxCampaignOrders: number | null;
  maxUsesPerCustomer: number | null;
  perCustomerPeriod: string | null;
  maxMonetaryPerOrderMinor: number | null;
  claimPolicy: string;
  couponCode: string | null;
  funderLimits: SellerParticipationFunderLimit[];
}

export interface SellerParticipationTermsDocument {
  currency: string;
  participationDeadline: string | null;
  benefits: SellerParticipationBenefit[];
  fundingPlans: SellerParticipationFundingPlan[];
  limits: SellerParticipationLimits | null;
}

export interface SellerParticipationScopeReference {
  selectionSetId: string;
  nodeId: string;
  setRevision: number;
  memberCount: number;
}

export interface SellerParticipationScopeGroup {
  kind: string;
  ids: string[];
  selections?: SellerParticipationScopeReference[];
}

export interface SellerParticipationScopePage {
  page: number;
  pageSize: number;
  ids: string[];
  sellerRelevantIds: string[] | null;
}

export interface SellerParticipationConditionNode {
  kind: string;
  operator: string | null;
  excluding: boolean;
  fact: string | null;
  includeDescendants: boolean;
  memberCount: number;
  children: SellerParticipationConditionNode[];
  productQuantities: { productId: string; requiredQuantity: number }[] | null;
  salePrice: { operator: string; threshold: string; upperThreshold: string | null; currency: string } | null;
  bundleRevisions: SellerParticipationBundleKey[] | null;
}

export interface SellerParticipationConditionSummary {
  mode: string;
  root: SellerParticipationConditionNode | null;
  complete: boolean;
  productLabels: Record<string, Record<string, string>>;
}

export interface SellerParticipationTerms {
  /** Scale frozen by Pricing at confirmation; absent for historical letters. */
  currencyDecimalPlaces?: number | null;
  revisionId: string;
  revisionNumber: number;
  lifecycle: string;
  currency: string;
  market: string | null;
  effectiveFrom: string;
  effectiveTo: string | null;
  participationDeadline: string | null;
  termsFingerprint: string;
  document: SellerParticipationTermsDocument;
  itemScope: SellerParticipationScopeGroup[];
  conditions: SellerParticipationConditionSummary;
}

export interface SellerGiftReplacementShare {
  allocationId: string;
  allocationOrder: number;
  partyType: string;
  partyId: string | null;
  shareBps: number;
  shareAmountMinor: number;
}

export interface SellerGiftReplacementSide {
  revisionId: string;
  benefitId: string;
  tierId: string | null;
  giftRowId: string;
  rowKind: string;
  referenceOfferId: string;
  bundleId: string | null;
  bundleRevision: number | null;
  quantity: number;
  authority: string;
  planId: string;
  market: string;
  currency: string;
  currencyDecimalPlaces: number;
  salesChannel: number;
  priceId: string;
  unitPriceMinor: number;
  totalMinor: number;
  customerChargeMinor: number;
  shares: SellerGiftReplacementShare[];
}

export interface SellerGiftReplacementRow {
  giftRowId: string;
  benefitId: string;
  tierId: string | null;
  rowKind: string;
  referenceOfferId: string;
  bundleId: string | null;
  bundleRevision: number | null;
  quantity: number;
}

export interface SellerGiftReplacementProposal {
  proposalId: string;
  requestId: string;
  campaignId: string;
  campaignRevision: number;
  revisionId: string;
  proposalVersion: number;
  status: string;
  termsFingerprint: string;
  originalTermsFingerprint: string;
  proposedTermsFingerprint: string;
  benefitId: string;
  tierId: string | null;
  giftRowId: string;
  originalRowKind: string;
  originalReferenceOfferId: string;
  originalBundleId: string | null;
  originalBundleRevision: number | null;
  proposedRowKind: string;
  proposedReferenceOfferId: string;
  proposedBundleId: string | null;
  proposedBundleRevision: number | null;
  quantity: number;
  authority: string;
  planId: string;
  market: string;
  currency: string;
  currencyDecimalPlaces: number;
  salesChannel: number;
  proposedPriceId: string;
  proposedUnitPriceMinor: number;
  proposedTotalMinor: number;
  customerChargeMinor: number;
  original: SellerGiftReplacementSide | null;
  proposed: SellerGiftReplacementSide | null;
  responseDeadline: string;
  submittedByPartyId: string;
  submittedAt: string;
  decidedByActorId: string | null;
  decidedAt: string | null;
}

export interface SellerGiftReplacementAgreement {
  agreementId: string;
  proposalId: string;
  requestId: string;
  campaignId: string;
  campaignRevision: number;
  revisionId: string;
  termsFingerprint: string;
  sellerPartyId: string;
  proposalVersion: number;
  benefitId: string;
  tierId: string | null;
  giftRowId: string;
  original: SellerGiftReplacementSide | null;
  proposed: SellerGiftReplacementSide | null;
  approvedByActorId: string;
  approvedAt: string;
}

export interface SellerGiftReplacementQuote {
  requestId: string;
  campaignId: string;
  campaignRevision: number;
  revisionId: string;
  revisionTermsFingerprint: string;
  responseDeadline: string;
  sellerPartyId: string;
  giftRowId: string;
  benefitId: string;
  tierId: string | null;
  original: SellerGiftReplacementSide;
  proposed: SellerGiftReplacementSide;
  originalTermsFingerprint: string;
  proposedTermsFingerprint: string;
  termsFingerprint: string;
}

export interface SellerGiftReplacementSelection {
  giftRowId: string;
  proposedRowKind: "offer" | "bundle";
  proposedReferenceOfferId: string;
  proposedBundleId: string | null;
  proposedBundleRevision: number | null;
}

export interface SellerParticipationLetter extends SellerParticipationInboxRow {
  /** فقط برای گیرندهٔ تأییدشده و تا پیش از مهلت و در وضعیت pending صادق است. */
  canRespond: boolean;
  canAccept: boolean;
  terms: SellerParticipationTerms | null;
  termsStale: boolean;
  allowSellerGiftReplacement: boolean;
  canProposeGiftReplacement: boolean;
  replaceableGiftRows: SellerGiftReplacementRow[];
  pendingGiftReplacement: SellerGiftReplacementProposal | null;
  giftReplacementHistory: SellerGiftReplacementProposal[];
  effectiveGiftReplacement: SellerGiftReplacementAgreement | null;
}

