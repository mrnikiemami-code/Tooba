export interface SellerParticipationGiftRow {
  rowId: string;
  rowKind: string;
  offerId: string | null;
  bundleId: string | null;
  bundleRevision: number | null;
  quantity: number;
  quantityExact: string | null;
}

export interface SellerParticipationSetPriceTarget {
  targetId: string;
  targetKind: "offer" | "bundle";
  offerId: string | null;
  bundleId: string | null;
  bundleRevision: number | null;
  specialPriceMinor: number;
  currency: string;
}

export interface SellerParticipationCombinationItem {
  combinationItemId: string;
  productId: string;
  requiredQuantity: number;
}

export interface SellerParticipationTierComponent {
  componentId: string;
  componentKind: string;
  percentageBps: number | null;
  amountMinor: number | null;
}

export interface SellerParticipationBenefitCap {
  benefitId: string;
  unit: string;
  capAmount: number | null;
  quantityAmount: number | null;
  quantityAmountExact: string | null;
  quantityPrecision: number | null;
  complete: boolean;
}

export interface SellerParticipationTierCap {
  capId: string;
  targetKind: string;
  componentId: string | null;
  tierGiftId: string | null;
  unit: string;
  capAmount: number | null;
}

export interface SellerParticipationTier {
  tierId: string;
  basis: string;
  quantityFrom: number | null;
  quantityTo: number | null;
  quantityFromExact: string | null;
  quantityToExact: string | null;
  spendFromMinor: number | null;
  spendToMinor: number | null;
  components: SellerParticipationTierComponent[];
  gifts: SellerParticipationGiftRow[];
  caps: SellerParticipationTierCap[];
}

export interface SellerParticipationBenefit {
  benefitId: string;
  form: string;
  family: string;
  tierBasis: string | null;
  tierMode: string | null;
  quantityPrecision: number | null;
  repeatStepExact: string | null;
  setPriceScopeMode: string | null;
  setPriceScopeBinding: string | null;
  complete: boolean;
  receiptMode: string | null;
  repeatStep: number | null;
  repeatCap: number | null;
  percentageBps: number | null;
  amountMinor: number | null;
  fixedMode: string | null;
  setPriceVariant: string | null;
  bundleId: string | null;
  bundleRevision: number | null;
  bundleCompositionMode: string | null;
  chooseNCount: number | null;
  bundlePriceMinor: number | null;
  chooseCount: number | null;
  shippingDiscountKind: string | null;
  shippingMethodScope: string | null;
  shippingPercentageBps: number | null;
  shippingAmountMinor: number | null;
  creditVersion: string | null;
  creditKind: string | null;
  creditPercentageBps: number | null;
  creditAmountMinor: number | null;
  creditExpiryKind: string | null;
  creditExpiryDays: number | null;
  loyaltyVersion: string | null;
  loyaltyAwardMode: string | null;
  loyaltyFixedPoints: number | null;
  loyaltyIncrementMinor: number | null;
  loyaltyPointsPerIncrement: number | null;
  giftItems: SellerParticipationGiftRow[];
  setPriceTargets: SellerParticipationSetPriceTarget[];
  combinationItems: SellerParticipationCombinationItem[];
  shippingMethods: string[];
  tiers: SellerParticipationTier[];
  caps: SellerParticipationBenefitCap[];
}
