/**
 * TOOBA-PROMOTION-P0 — وابستگی‌های حل‌نشدهٔ هر الگو (دروازهٔ صریح).
 */
import type { PreviewLocalizedText } from "./preview-model.ts";

/**
 * وابستگی‌های حل‌نشدهٔ هر الگو. این‌ها «دروازه»ی صریح‌اند، نه ادعای اجرایی:
 * تا تصویب مالک، سود عددی برای این الگوها اثبات نمی‌شود.
 */
export type PreviewPatternDependency = {
  code: string;
  labels: PreviewLocalizedText;
};

export const PREVIEW_PATTERN_DEPENDENCIES: Readonly<Record<string, PreviewPatternDependency>> = {
  P20: {
    code: "history-last-purchase-window",
    labels: { "lang-fa": "نیازمند واقعیت پنجرهٔ آخرین خرید از مالک تاریخچه", "lang-en": "Requires last-purchase window fact from History owner" },
  },
  P30: {
    code: "payment-method-policy",
    labels: { "lang-fa": "پروموشن روش پرداخت تا تصویب مالک غیرفعال است", "lang-en": "Payment-method promotion disabled until owner approval" },
  },
  P32: {
    code: "wallet-deferred-owner",
    labels: { "lang-fa": "اعتبار معوق نیازمند مالک کیف پول/تسویه", "lang-en": "Deferred credit requires Wallet/Settlement owner" },
  },
  P33: {
    code: "loyalty-owner-p2",
    labels: { "lang-fa": "امتیاز وفاداری مالکیت P2", "lang-en": "Loyalty points are a P2 ownership item" },
  },
  P34: {
    code: "referral-owner-p2",
    labels: { "lang-fa": "معرفی مشتری مالکیت P2", "lang-en": "Referral is a P2 ownership item" },
  },
};

export function previewPatternDependency(patternId: string): PreviewPatternDependency | null {
  return PREVIEW_PATTERN_DEPENDENCIES[patternId] ?? null;
}
