"use client";

/**
 * TOOBA-PROMOTION-P0 — فهرست مدیریت کمپین‌ها (پیش‌نمایش طراحی).
 *
 * - فقط state درون‌حافظه؛ هیچ درخواست/ذخیره‌سازی/مسیر تولیدی لمس نمی‌شود.
 * - در عرض کم، هر کمپین یک کارت است (نه جدول با اسکرول افقی)؛ در عرض بزرگ، همان داده در
 *   شبکهٔ سه‌ستونی نمایش می‌یابد.
 * - وضعیت، بازهٔ اعتبار، سهم تأمین، بودجه و سقف مصرف هر کمپین یک‌جا دیده می‌شود.
 */

import { useMemo, useState } from "react";
import { Badge, Button, Card, EmptyState, Select } from "../../../../design-system";
import {
  PREVIEW_CAMPAIGN_STATUSES,
  previewLimitState,
  previewLocaleLanguageId,
  previewPattern,
  previewTextFor,
  type PreviewCampaign,
  type PreviewCampaignStatus,
  type PreviewLocale,
} from "./preview-model.ts";
import {
  formatPreviewDateRange,
  formatPreviewFundingSplit,
  formatPreviewMoney,
  formatPreviewNumber,
  previewStatusLabel,
  previewStackingLabel,
  previewStatusTone,
  type PreviewMessages,
} from "./preview-i18n.ts";

type PreviewCampaignListProps = {
  campaigns: readonly PreviewCampaign[];
  locale: PreviewLocale;
  messages: PreviewMessages;
  selectedId: string;
  onSelect: (campaignId: string) => void;
  onOpen: (campaignId: string, screen: "rule-builder" | "rewards" | "simulator") => void;
  onChangeStatus: (campaignId: string, status: PreviewCampaignStatus) => void;
};

/** نشان بودجه/سهم مصرف؛ بدون رنگ خام تازه، فقط نقش‌های DS. */
function UsageBar({ ratio, tone = "primary" }: { ratio: number; tone?: "primary" | "warning" | "danger" }) {
  const percent = Math.round(Math.min(1, Math.max(0, ratio)) * 100);
  const color = tone === "danger" ? "bg-danger" : tone === "warning" ? "bg-warning" : "bg-primary";
  return (
    <div className="mt-1 h-1.5 w-full overflow-hidden rounded-full bg-secondary" role="img" aria-label={`${percent}%`}>
      <div className={`h-full rounded-full ${color}`} style={{ width: `${percent}%` }} />
    </div>
  );
}

export function PreviewCampaignList({
  campaigns,
  locale,
  messages,
  selectedId,
  onSelect,
  onOpen,
  onChangeStatus,
}: PreviewCampaignListProps) {
  const [statusFilter, setStatusFilter] = useState<PreviewCampaignStatus | "all">("all");
  const languageId = previewLocaleLanguageId(locale);

  const counts = useMemo(() => {
    const map = new Map<PreviewCampaignStatus, number>();
    for (const status of PREVIEW_CAMPAIGN_STATUSES) {
      map.set(status, campaigns.filter((campaign) => campaign.status === status).length);
    }
    return map;
  }, [campaigns]);

  const visible = useMemo(
    () => (statusFilter === "all" ? campaigns : campaigns.filter((campaign) => campaign.status === statusFilter)),
    [campaigns, statusFilter],
  );

  const totals = useMemo(() => {
    let consumed = 0;
    let budget = 0;
    let used = 0;
    for (const campaign of campaigns) {
      if (campaign.limits.budgetMinor !== null) {
        budget += campaign.limits.budgetMinor;
        consumed += campaign.limits.consumedMinor;
      }
      used += campaign.limits.usedTotal;
    }
    return { consumed, budget, used };
  }, [campaigns]);

  const nameOf = (campaign: PreviewCampaign): string =>
    previewTextFor(campaign.names, languageId) || campaign.id;

  return (
    <section className="space-y-4" data-testid="promotion-preview-campaigns">
      <div className="flex flex-wrap items-end justify-between gap-3">
        <div>
          <h2 className="text-lg font-black text-foreground">{messages.navCampaigns}</h2>
          <p className="mt-1 max-w-2xl text-xs text-muted">{messages.campaignsSubtitle}</p>
        </div>
        <Badge tone="neutral">
          {formatPreviewNumber(campaigns.length, locale)} · {messages.sampleBadge}
        </Badge>
      </div>

      <div className="grid gap-2 sm:grid-cols-3">
        <Card className="!p-3">
          <p className="text-[11px] font-bold text-muted">{messages.statusActive}</p>
          <p className="mt-1 text-xl font-black tabular-nums">{formatPreviewNumber(counts.get("active") ?? 0, locale)}</p>
        </Card>
        <Card className="!p-3">
          <p className="text-[11px] font-bold text-muted">{messages.budgetConsumed}</p>
          <p className="mt-1 text-xl font-black tabular-nums">{formatPreviewMoney(totals.consumed, locale)}</p>
          <p className="text-[11px] text-muted">
            {messages.ofTotal.replace("{total}", formatPreviewMoney(totals.budget, locale))}
          </p>
        </Card>
        <Card className="!p-3">
          <p className="text-[11px] font-bold text-muted">{messages.quotaUsed}</p>
          <p className="mt-1 text-xl font-black tabular-nums">{formatPreviewNumber(totals.used, locale)}</p>
          <p className="text-[11px] text-muted">{messages.nothingSaved}</p>
        </Card>
      </div>

      <div role="group" aria-label={messages.status} className="flex flex-wrap gap-1">
        <Button
          type="button"
          tone={statusFilter === "all" ? "primary" : "secondary"}
          className="px-2 text-xs"
          aria-pressed={statusFilter === "all"}
          onClick={() => setStatusFilter("all")}
        >
          {messages.all} ({formatPreviewNumber(campaigns.length, locale)})
        </Button>
        {PREVIEW_CAMPAIGN_STATUSES.map((status) => (
          <Button
            key={status}
            type="button"
            tone={statusFilter === status ? "primary" : "secondary"}
            className="px-2 text-xs"
            aria-pressed={statusFilter === status}
            data-testid={`promotion-preview-filter-${status}`}
            onClick={() => setStatusFilter(status)}
          >
            {previewStatusLabel(status, locale)} ({formatPreviewNumber(counts.get(status) ?? 0, locale)})
          </Button>
        ))}
      </div>

      {visible.length === 0 ? (
        <EmptyState title={messages.noCampaignSelected} detail={messages.selectCampaignHint} />
      ) : (
        <ul className="grid gap-3 xl:grid-cols-2">
          {visible.map((campaign) => {
            const limits = previewLimitState(campaign.limits);
            const pattern = previewPattern(campaign.patternId);
            const selected = campaign.id === selectedId;
            return (
              <li key={campaign.id}>
                <Card
                  className={
                    selected
                      ? "!p-3 ring-2 ring-primary ring-offset-1"
                      : "!p-3 transition-colors hover:border-primary/40"
                  }
                >
                  <div className="flex flex-wrap items-start justify-between gap-2">
                    <div className="min-w-0">
                      <div className="flex flex-wrap items-center gap-1.5">
                        <span className="font-mono text-[11px] text-muted" dir="ltr">
                          {campaign.patternId}
                        </span>
                        <Badge tone={previewStatusTone(campaign.status)}>{previewStatusLabel(campaign.status, locale)}</Badge>
                        {selected ? <Badge tone="info">{messages.selected}</Badge> : null}
                      </div>
                      <h3 className="mt-1 truncate text-sm font-black text-foreground">{nameOf(campaign)}</h3>
                      <p className="mt-0.5 truncate text-[11px] text-muted" title={pattern?.axes ?? ""}>
                        {pattern ? previewTextFor(pattern.titles, languageId) : campaign.patternId}
                      </p>
                    </div>
                    <label className="text-[11px]">
                      <span className="sr-only">{messages.status}</span>
                      <Select
                        className="w-32"
                        value={campaign.status}
                        aria-label={`${messages.status}: ${nameOf(campaign)}`}
                        data-testid={`promotion-preview-status-${campaign.id}`}
                        onChange={(event) => onChangeStatus(campaign.id, event.target.value as PreviewCampaignStatus)}
                      >
                        {PREVIEW_CAMPAIGN_STATUSES.map((status) => (
                          <option key={status} value={status}>
                            {previewStatusLabel(status, locale)}
                          </option>
                        ))}
                      </Select>
                    </label>
                  </div>

                  <p className="mt-2 text-[11px] text-muted">
                    <span className="font-bold text-foreground">{messages.validity}: </span>
                    {formatPreviewDateRange(campaign.validFrom, campaign.validTo, locale)}
                  </p>

                  <div className="mt-2 grid gap-2 sm:grid-cols-3">
                    <div className="rounded-lg bg-secondary/50 p-2">
                      <p className="text-[11px] font-bold text-muted">{messages.funding}</p>
                      <p className="mt-0.5 text-[11px] text-foreground">
                        {formatPreviewFundingSplit(campaign.rewards[0]?.funding ?? { platformBps: 0, sellerBps: 0, partnerBps: 0 }, locale)}
                      </p>
                    </div>
                    <div className="rounded-lg bg-secondary/50 p-2">
                      <p className="text-[11px] font-bold text-muted">{messages.budget}</p>
                      {limits.budgetRemainingMinor === null ? (
                        <p className="mt-0.5 text-[11px] text-muted">{messages.noBudget}</p>
                      ) : (
                        <>
                          <p className="mt-0.5 text-[11px] tabular-nums text-foreground">
                            {formatPreviewMoney(limits.budgetRemainingMinor, locale)}
                            <span className="text-muted"> {messages.budgetRemaining}</span>
                          </p>
                          <UsageBar
                            ratio={limits.budgetRatio ?? 0}
                            tone={(limits.budgetRatio ?? 0) >= 0.95 ? "danger" : (limits.budgetRatio ?? 0) >= 0.8 ? "warning" : "primary"}
                          />
                        </>
                      )}
                    </div>
                    <div className="rounded-lg bg-secondary/50 p-2">
                      <p className="text-[11px] font-bold text-muted">{messages.quota}</p>
                      <p className="mt-0.5 text-[11px] tabular-nums text-foreground">
                        {limits.totalRemaining === null
                          ? messages.unlimited
                          : `${formatPreviewNumber(limits.totalRemaining, locale)} ${messages.budgetRemaining}`}
                      </p>
                      <p className="text-[11px] text-muted">{previewStackingLabel(campaign.stacking, locale)}</p>
                    </div>
                  </div>

                  <div className="mt-2 flex flex-wrap items-center gap-1.5">
                    <Button
                      type="button"
                      tone={selected ? "primary" : "secondary"}
                      className="px-2 text-xs"
                      onClick={() => onSelect(campaign.id)}
                      data-testid={`promotion-preview-select-${campaign.id}`}
                    >
                      {selected ? messages.selected : messages.edit}
                    </Button>
                    <Button type="button" tone="ghost" className="px-2 text-xs" onClick={() => onOpen(campaign.id, "rule-builder")}>
                      {messages.navRuleBuilder}
                    </Button>
                    <Button type="button" tone="ghost" className="px-2 text-xs" onClick={() => onOpen(campaign.id, "rewards")}>
                      {messages.navRewards}
                    </Button>
                    <Button type="button" tone="ghost" className="px-2 text-xs" onClick={() => onOpen(campaign.id, "simulator")}>
                      {messages.simulate}
                    </Button>
                    <span className="ms-auto text-[11px] text-muted">
                      {messages.rewardCount.replace("{count}", formatPreviewNumber(campaign.rewards.length, locale))}
                      {" · "}
                      {messages.priority} {formatPreviewNumber(campaign.priority, locale)}
                    </span>
                  </div>
                </Card>
              </li>
            );
          })}
        </ul>
      )}
      <p className="text-[11px] text-muted">
        {messages.boundaryNote} {messages.nothingSaved}
      </p>
    </section>
  );
}
