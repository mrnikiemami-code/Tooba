/**
 * TOOBA-PROMOTION-P0 — پول، نرخ و تأمین در واحد صحیح (minor unit / basis point).
 */

/* ————————————————————— پول و نرخ ————————————————————— */

/**
 * همهٔ مبالغ در واحد صحیح (minor unit) نگه داشته می‌شوند؛ هیچ float در مسیر محاسبه نیست.
 * نرخ درصد به basis point (۰..۱۰۰۰۰) است، معادل decimal rate در kernel با دقت ۴ رقم.
 */
export type PreviewFundedAmounts = { platformMinor: number; sellerMinor: number; partnerMinor: number };

export type PreviewFundingSplit = { platformBps: number; sellerBps: number; partnerBps: number };

export const PREVIEW_FUNDING_FULL_BPS = 10000;

export function previewFundingTotalBps(split: PreviewFundingSplit): number {
  return split.platformBps + split.sellerBps + split.partnerBps;
}

export function previewFundingIsValid(split: PreviewFundingSplit): boolean {
  return (
    [split.platformBps, split.sellerBps, split.partnerBps].every((value) => Number.isInteger(value) && value >= 0 && value <= PREVIEW_FUNDING_FULL_BPS) &&
    previewFundingTotalBps(split) === PREVIEW_FUNDING_FULL_BPS
  );
}

/** نوع تأمین: یک پرداخت‌کنندهٔ کامل یا «مشترک» (فقط حالت مشترک تخصیص نشان می‌دهد). */
export type PreviewFundingMode = "seller" | "platform" | "partner" | "shared";

export function previewFundingMode(split: PreviewFundingSplit): PreviewFundingMode | "invalid" {
  if (!previewFundingIsValid(split)) return "invalid";
  const active = ([
    ["seller", split.sellerBps],
    ["platform", split.platformBps],
    ["partner", split.partnerBps],
  ] as const).filter(([, bps]) => bps > 0);
  if (active.length === 1) return active[0]![0];
  return "shared";
}

/** فقط تأمین مشترک جزئیات تخصیص را باز می‌کند. */
export function previewFundingRequiresAllocation(split: PreviewFundingSplit): boolean {
  return previewFundingMode(split) === "shared";
}

/**
 * دروازهٔ سیاست‌های حل‌نشدهٔ تأمین. هیچ سیاستی اختراع نمی‌شود؛ فقط برچسب «نیازمند تصویب مالک».
 * تأمین شریک مجاز فقط با توافق مالی معتبر ممکن است و تا آن زمان gated است.
 */
export type PreviewFundingPolicyGate = "partner-agreement-required";

export function previewFundingPolicyGates(split: PreviewFundingSplit): PreviewFundingPolicyGate[] {
  const gates: PreviewFundingPolicyGate[] = [];
  if (split.partnerBps > 0) gates.push("partner-agreement-required");
  return gates;
}

/** گرد کردن نیمه‌دور از صفر روی واحد صحیح؛ تنها سیاست گردکردن مسیر تخفیف. */
export function previewRoundMinor(value: number): number {
  return value >= 0 ? Math.floor(value + 0.5) : Math.ceil(value - 0.5);
}

/** نرخ روی مبلغ؛ ورودی/خروجی واحد صحیح. */
export function previewApplyRate(amountMinor: number, bps: number): number {
  if (!Number.isFinite(amountMinor) || !Number.isFinite(bps) || amountMinor <= 0 || bps <= 0) return 0;
  return previewRoundMinor((amountMinor * bps) / PREVIEW_FUNDING_FULL_BPS);
}

/**
 * تخصیص یک مبلغ صحیح روی وزن‌ها با largest-remainder؛
 * جمع خروجی همیشه دقیقاً برابر `amountMinor` است (بدون ریال گم‌شده).
 */
export function previewAllocate(amountMinor: number, weights: readonly number[]): number[] {
  const total = weights.reduce((sum, weight) => sum + Math.max(0, weight), 0);
  if (amountMinor <= 0 || weights.length === 0 || total <= 0) return weights.map(() => 0);
  const shares = weights.map((weight) => Math.max(0, weight));
  const raw = shares.map((weight) => (amountMinor * weight) / total);
  const floors = raw.map((value) => Math.floor(value));
  let remainder = amountMinor - floors.reduce((sum, value) => sum + value, 0);
  const order = raw
    .map((value, index) => ({ index, fraction: value - Math.floor(value) }))
    .sort((a, b) => b.fraction - a.fraction || a.index - b.index);
  const result = [...floors];
  for (const item of order) {
    if (remainder <= 0) break;
    result[item.index] += 1;
    remainder -= 1;
  }
  return result;
}

/** تبدیل benefit به سه سهم تأمین‌کننده با همان largest-remainder. */
export function previewSplitFunding(amountMinor: number, split: PreviewFundingSplit): PreviewFundedAmounts {
  const [platformMinor, sellerMinor, partnerMinor] = previewAllocate(amountMinor, [
    split.platformBps,
    split.sellerBps,
    split.partnerBps,
  ]);
  return { platformMinor: platformMinor ?? 0, sellerMinor: sellerMinor ?? 0, partnerMinor: partnerMinor ?? 0 };
}

export function previewAddFunding(a: PreviewFundedAmounts, b: PreviewFundedAmounts): PreviewFundedAmounts {
  return {
    platformMinor: a.platformMinor + b.platformMinor,
    sellerMinor: a.sellerMinor + b.sellerMinor,
    partnerMinor: a.partnerMinor + b.partnerMinor,
  };
}

export const PREVIEW_ZERO_FUNDING: PreviewFundedAmounts = { platformMinor: 0, sellerMinor: 0, partnerMinor: 0 };
