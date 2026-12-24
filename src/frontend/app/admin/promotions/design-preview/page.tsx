import { Suspense } from "react";
import { CampaignCustomerSelectionReview, CampaignCustomerTreeReview, CommercialCampaignAdminReview, PromotionDesignPreviewScreen, type CampaignCustomerTreeScope, type CampaignCustomerScope } from "../../../../features/admin-promotions";
import { CustomerAudienceScreen, type AudienceOwner } from "../../../../features/admin-customer-audience";
import type { PreviewOwnerContext } from "../../../../features/admin-promotions/approved/preview-basic.tsx";
// Preview fixtures are configured here and stay local to this route; the screen itself is the single
// approved feature presentation, identical to the operational workspace.
import "./preview-fixtures.ts";

/**
 * TOOBA-PROMOTION-P0 — مسیر اختصاصی پیش‌نمایش طراحی «مدیریت کمپین تخفیف».
 *
 * این مسیر:
 * - در همان پوستهٔ احراز‌شدهٔ Admin قرار می‌گیرد (`app/admin/layout.tsx` + `AdminShell`) و هیچ
 *   gate/auth جدیدی دور نمی‌زند؛
 * - کمپین‌ها و سبدها fixture درون حافظه هستند؛ تنها خواندن مرجع ارز از API موجود Offer
 *   انجام می‌شود؛ مسیر عادی هیچ نوشتن کمپین/آفر ندارد؛ مسیر صریح S07 فقط معیار واقعی موجود و مجاز را باز می‌کند؛
 * - رفتار `/admin/promotions` و صفحهٔ جزئیات آفر را تغییر نمی‌دهد و تا تأیید ظاهری کاربر
 *   جایگزین هیچ مسیر زنده‌ای نمی‌شود.
 */
export default async function AdminPromotionDesignPreviewPage({
  searchParams,
}: {
  searchParams: Promise<{ previewOwner?: string; previewSeller?: string; s07Campaign?: string; s07Criterion?: string; s07Side?: string; s07Seller?: string; s08Campaign?: string; s08Seller?: string; s08Workspace?: string; s08Audience?: string }>;
}) {
  const { previewOwner, previewSeller, s07Campaign, s07Criterion, s07Side, s07Seller, s08Campaign, s08Seller, s08Workspace, s08Audience } = await searchParams;
  // Explicit persisted-criterion review only. Never connect preview fixture IDs to mutating APIs.
  const guid = (v: unknown): v is string => typeof v === "string"
    && /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(v)
    && v !== "00000000-0000-0000-0000-000000000000";
  // CustomerAudience management over the real owner routes in the current admin/seller scope.
  if (s08Audience === "1" && (s08Seller === undefined || guid(s08Seller))) {
    const owner: AudienceOwner = s08Seller ? { kind: "admin-seller", sellerPartyId: s08Seller.toLowerCase() } : { kind: "platform" };
    return <Suspense fallback={null}><div className="p-4 lg:p-6"><CustomerAudienceScreen owner={owner} /></div></Suspense>;
  }
  if (s08Workspace === "1" && (s08Seller === undefined || guid(s08Seller))) {
    const owner = s08Seller ? { kind: "admin-seller" as const, sellerPartyId: s08Seller.toLowerCase() } : { kind: "platform" as const };
    return <Suspense fallback={null}><div className="p-4 lg:p-6"><CommercialCampaignAdminReview owner={owner} /></div></Suspense>;
  }
  if (guid(s08Campaign) && (s08Seller === undefined || guid(s08Seller))) {
    const scope: CampaignCustomerTreeScope = {
      campaignId: s08Campaign.toLowerCase(),
      owner: s08Seller ? { kind: "admin-seller", sellerPartyId: s08Seller.toLowerCase() } : { kind: "platform" },
    };
    return <Suspense fallback={null}><div className="p-4 lg:p-6"><CampaignCustomerTreeReview key={JSON.stringify(scope)} scope={scope} /></div></Suspense>;
  }
  if (guid(s07Campaign) && guid(s07Criterion) && (s07Side === "include" || s07Side === "exclude")
      && (s07Seller === undefined || guid(s07Seller))) {
    const scope: CampaignCustomerScope = {
      campaignId: s07Campaign.toLowerCase(), criterionId: s07Criterion.toLowerCase(), side: s07Side,
      owner: s07Seller ? { kind: "admin-seller", sellerPartyId: s07Seller.toLowerCase() } : { kind: "platform" },
    };
    return <Suspense fallback={null}><div className="p-4 lg:p-6"><CampaignCustomerSelectionReview key={JSON.stringify(scope)} scope={scope} /></div></Suspense>;
  }
  // A seller-owned preview requires an actual authorized seller GUID. Without one we never
  // substitute a fixture/first-live seller; the screen stays platform-owned (marketplace-admin),
  // where the owner is chosen through the real paginated seller picker.
  const ownerContext: PreviewOwnerContext =
    previewOwner === "single-store"
      ? { kind: "single-store" }
      : previewOwner === "marketplace-seller" && guid(previewSeller)
        ? { kind: "marketplace-seller", sellerId: previewSeller.toLowerCase() }
        : { kind: "marketplace-admin" };

  return (
    <Suspense fallback={null}>
      <div className="p-4 lg:p-6">
        <PromotionDesignPreviewScreen ownerContext={ownerContext} />
      </div>
    </Suspense>
  );
}
