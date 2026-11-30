"use client";

/**
 * TOOBA-PROMOTION-P0 — پنل «دامنه» (پیش‌نمایش طراحی).
 *
 * دامنه فقط انتخاب خطوط را محدود می‌کند: محدودهٔ فروشنده، محافظت از تخفیف‌های دیگر
 * و استثناهای سبد. هیچ تخفیفی اینجا محاسبه یا ذخیره نمی‌شود.
 */

import { Card, Field, Input, Select } from "../../../../design-system";
import { previewEmptyScope, type PreviewCampaign, type PreviewCampaignScope, type PreviewLocale } from "./preview-model.ts";
import type { PreviewMessages } from "./preview-i18n.ts";

function splitIds(value: string): string[] {
  return value
    .split(",")
    .map((item) => item.trim())
    .filter(Boolean);
}

export function PreviewScope({
  campaign,
  locale,
  messages,
  onChange,
}: {
  campaign: PreviewCampaign;
  locale: PreviewLocale;
  messages: PreviewMessages;
  onChange: (scope: PreviewCampaignScope) => void;
}) {
  const scope = campaign.scope ?? previewEmptyScope();
  const patch = (next: Partial<PreviewCampaignScope>) => onChange({ ...scope, ...next });
  const yes = locale === "fa" ? "بله" : "Yes";
  const no = locale === "fa" ? "خیر" : "No";

  return (
    <Card className="!p-3">
      <div data-testid="promotion-preview-scope">
      <h3 className="text-sm font-black text-foreground">{messages.scopeTitle}</h3>
      <div className="mt-2 grid gap-2 sm:grid-cols-2">
        <Field id="scope-seller-scoped" label={messages.scopeSellerScoped}>
          <Select
            value={scope.sellerScoped ? "yes" : "no"}
            onChange={(event) => patch({ sellerScoped: event.target.value === "yes" })}
            data-testid="promotion-preview-scope-seller-toggle"
          >
            <option value="no">{no}</option>
            <option value="yes">{yes}</option>
          </Select>
        </Field>
        <Field id="scope-seller-ids" label={messages.scopeSellerIds}>
          <Input
            dir="ltr"
            value={scope.sellerIds.join(", ")}
            disabled={!scope.sellerScoped}
            onChange={(event) => patch({ sellerIds: splitIds(event.target.value) })}
            data-testid="promotion-preview-scope-seller-ids"
          />
        </Field>
        <Field id="scope-protection" label={messages.scopeProtection}>
          <Select
            value={scope.protectedFromOtherDiscounts ? "yes" : "no"}
            onChange={(event) => patch({ protectedFromOtherDiscounts: event.target.value === "yes" })}
            data-testid="promotion-preview-scope-protection"
          >
            <option value="no">{no}</option>
            <option value="yes">{yes}</option>
          </Select>
        </Field>
        <Field id="scope-excluded" label={messages.scopeExcluded}>
          <Input
            dir="ltr"
            value={scope.excludedOfferIds.join(", ")}
            onChange={(event) => patch({ excludedOfferIds: splitIds(event.target.value) })}
            data-testid="promotion-preview-scope-excluded"
          />
        </Field>
      </div>
      <p className="mt-2 text-[11px] text-muted">{messages.scopeNote}</p>
      </div>
    </Card>
  );
}
