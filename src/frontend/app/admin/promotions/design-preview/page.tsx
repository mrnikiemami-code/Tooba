import { Suspense } from "react";
import { PromotionDesignPreviewScreen } from "./design-preview-screen.tsx";

/**
 * TOOBA-PROMOTION-P0 — مسیر اختصاصی پیش‌نمایش طراحی «مدیریت کمپین تخفیف».
 *
 * این مسیر:
 * - در همان پوستهٔ احراز‌شدهٔ Admin قرار می‌گیرد (`app/admin/layout.tsx` + `AdminShell`) و هیچ
 *   gate/auth جدیدی دور نمی‌زند؛
 * - هیچ خواندن سرور، هیچ credential، هیچ فراخوانی شبکه و هیچ داده‌ای از فروشگاه واقعی ندارد؛
 *   کل محتوا fixture صریح و درون‌حافظه است؛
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
