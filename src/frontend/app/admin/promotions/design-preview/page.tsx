import { Suspense } from "react";
import { PromotionDesignPreviewScreen } from "./design-preview-screen.tsx";

/**
 * TOOBA-PROMOTION-P0 — مسیر اختصاصی پیش‌نمایش طراحی «مدیریت کمپین تخفیف».
 *
 * این مسیر:
 * - در همان پوستهٔ احراز‌شدهٔ Admin قرار می‌گیرد (`app/admin/layout.tsx` + `AdminShell`) و هیچ
 *   gate/auth جدیدی دور نمی‌زند؛
 * - کمپین‌ها و سبدها fixture درون حافظه هستند؛ تنها خواندن مرجع ارز از API موجود Offer
 *   انجام می‌شود؛ هیچ نوشتن کمپین/آفر و هیچ اتصال جدیدی وجود ندارد؛
 * - رفتار `/admin/promotions` و صفحهٔ جزئیات آفر را تغییر نمی‌دهد و تا تأیید ظاهری کاربر
 *   جایگزین هیچ مسیر زنده‌ای نمی‌شود.
 */
export default function AdminPromotionDesignPreviewPage() {
  return (
    <Suspense fallback={null}>
      <div className="p-4 lg:p-6">
        <PromotionDesignPreviewScreen />
      </div>
    </Suspense>
  );
}
