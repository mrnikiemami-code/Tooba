"use client";

/**
 * TOOBA-PROMOTION-P0 — کتابخانهٔ ۳۵ الگو (پیش‌نمایش طراحی).
 *
 * هر الگو یک «پیکربندی شروع» است و به خانوادهٔ محورهایش گروه‌بندی می‌شود. انتخاب الگو فقط یک
 * پیش‌نویس درون‌حافظه می‌سازد که در زبانه‌های شرایط/مزایای کمپین قابل ویرایش است؛ هیچ انتشار/ذخیره‌ای نیست.
 */

import { useApprovedCatalog } from "./catalog-context.tsx";
import { previewCulture } from "./preview-model-language.ts";
import { useMemo, useState } from "react";
import { Badge, Button, Card, Dialog, EmptyState, Input } from "../../../design-system";
import {
  PREVIEW_PATTERN_FAMILIES,
  previewLocaleLanguageId,
  previewTextFor,
  type PreviewLocale,
  type PreviewPattern,
  type PreviewPatternFamily,
  type PreviewRewardKind,
} from "./preview-model.ts";
import { previewTemplateSeed } from "./catalog.ts";
import { previewConditionLeafCount } from "./preview-condition-builder.tsx";
import {
  previewFamilyLabel,
  previewRewardKindLabel,
  previewStackingLabel,
  type PreviewMessages,
} from "./preview-i18n.ts";

const REWARD_CHIP_LIMIT = 3;

/** فاز نمایشی الگو (UI-local): P2 فقط برای مالکیت‌های معوق؛ سایر موارد P1. */
const PHASE_KEYS: Readonly<Record<string, keyof PreviewMessages>> = {
  P32: "templatePhaseP2",
  P33: "templatePhaseP2",
  P34: "templatePhaseP2",
};

function templatePhase(patternId: string): keyof PreviewMessages {
  return PHASE_KEYS[patternId] ?? "templatePhaseP1";
}

export function PreviewTemplates({
  patterns,
  locale,
  messages,
  onApply,
}: {
  patterns: readonly PreviewPattern[];
  locale: PreviewLocale;
  messages: PreviewMessages;
  onApply: (patternId: string) => string | null;
}) {
  const { PREVIEW_TEMPLATE_CONFIGS, previewPatternDependency } = useApprovedCatalog();
  const [family, setFamily] = useState<PreviewPatternFamily | "all">("all");
  const [query, setQuery] = useState("");
  const [detailId, setDetailId] = useState<string | null>(null);
  const [appliedNote, setAppliedNote] = useState<string | null>(null);
  const languageId = previewLocaleLanguageId(locale);

  const visible = useMemo(() => {
    const needle = query.trim().toLowerCase();
    return patterns.filter((pattern) => {
      if (family !== "all" && pattern.family !== family) return false;
      if (needle.length === 0) return true;
      return (
        pattern.id.toLowerCase().includes(needle) ||
        previewTextFor(pattern.titles, "lang-fa").toLowerCase().includes(needle) ||
        previewTextFor(pattern.titles, "lang-en").toLowerCase().includes(needle)
      );
    });
  }, [patterns, family, query]);

  const grouped = useMemo(
    () =>
      PREVIEW_PATTERN_FAMILIES.map((familyId) => ({
        family: familyId,
        rows: visible.filter((pattern) => pattern.family === familyId),
      })).filter((group) => group.rows.length > 0),
    [visible],
  );

  const detail = detailId ? patterns.find((pattern) => pattern.id === detailId) : undefined;
  const detailConfig = detailId ? PREVIEW_TEMPLATE_CONFIGS[detailId] : undefined;

  const apply = (patternId: string) => {
    const note = onApply(patternId);
    setAppliedNote(note);
    setDetailId(null);
  };

  return (
    <section className="space-y-3" data-testid="promotion-preview-templates">
      <div className="flex flex-wrap items-end justify-between gap-2">
        <div>
          <h2 className="text-lg font-black text-foreground">{messages.templatesTitle}</h2>
          <p className="mt-1 max-w-3xl text-xs text-muted">{messages.templatesSubtitle}</p>
        </div>
        <Badge tone="info">
          {messages.templatesCount
            .replace("{count}", String(visible.length))
            .replace("{total}", String(patterns.length))}
        </Badge>
      </div>

      <div className="grid gap-2 sm:grid-cols-[1fr_16rem]">
        <label className="text-[11px]">
          <span className="font-bold text-muted">{messages.templateSearchLabel}</span>
          <Input
            className="mt-1"
            value={query}
            placeholder={messages.templateSearchPlaceholder}
            onChange={(event) => setQuery(event.target.value)}
          />
        </label>
        <div role="group" aria-label={messages.templateFamilyFilter} className="flex flex-wrap content-end gap-1">
          <Button
            type="button"
            tone={family === "all" ? "primary" : "secondary"}
            className="px-2 text-[11px]"
            aria-pressed={family === "all"}
            onClick={() => setFamily("all")}
          >
            {messages.templateFamilyAll}
          </Button>
          {PREVIEW_PATTERN_FAMILIES.map((familyId) => (
            <Button
              key={familyId}
              type="button"
              tone={family === familyId ? "primary" : "secondary"}
              className="px-2 text-[11px]"
              aria-pressed={family === familyId}
              onClick={() => setFamily(familyId)}
            >
              {previewFamilyLabel(familyId, locale)}
            </Button>
          ))}
        </div>
      </div>

      {appliedNote ? (
        <p role="status" className="rounded-lg border border-success/40 bg-success/10 px-2 py-1.5 text-xs font-bold text-success">
          {appliedNote}
        </p>
      ) : null}

      {grouped.length === 0 ? (
        <EmptyState title={messages.noCampaignSelected} detail={messages.templateSearchPlaceholder} />
      ) : (
        grouped.map((group) => (
          <div key={group.family} className="space-y-2">
            <div className="flex items-center gap-2 border-b border-border pb-1">
              <h3 className="text-sm font-black text-foreground">{previewFamilyLabel(group.family, locale)}</h3>
              <Badge tone="neutral">{group.rows.length}</Badge>
            </div>
            <ul className="grid gap-2 md:grid-cols-2 xl:grid-cols-3">
              {group.rows.map((pattern) => {
                const config = PREVIEW_TEMPLATE_CONFIGS[pattern.id];
                const rewardKinds = config ? [...new Set(config.rewards.map((reward) => reward.kind))] : [];
                const dependency = previewPatternDependency(pattern.id);
                return (
                  <li key={pattern.id}>
                    <Card className="flex h-full flex-col !p-3">
                      <div className="flex flex-wrap items-center justify-between gap-1">
                        <span className="font-mono text-[11px] text-muted" dir="ltr">
                          {pattern.id}
                        </span>
                        <div className="flex flex-wrap items-center gap-1">
                          <Badge tone="neutral">{previewFamilyLabel(pattern.family, locale)}</Badge>
                          <Badge tone={dependency ? "warning" : "success"}>{dependency ? messages.templateGated : messages.templateReady}</Badge>
                          <Badge tone="info">{messages[templatePhase(pattern.id)]}</Badge>
                        </div>
                      </div>
                      {dependency ? <p className="mt-1 line-clamp-2 text-[11px] text-warning">{previewTextFor(dependency.labels, languageId)}</p> : null}
                      <h4 className="mt-1 text-sm font-bold text-foreground">{previewTextFor(pattern.titles, languageId)}</h4>
                      <p className="mt-0.5 line-clamp-2 text-[11px] text-muted" dir="ltr">
                        {pattern.axes}
                      </p>
                      <div className="mt-1 flex flex-wrap gap-1">
                        {rewardKinds.slice(0, REWARD_CHIP_LIMIT).map((kind) => (
                          <span key={kind} className="rounded-full bg-secondary px-1.5 py-0.5 text-[10px] text-muted">
                            {previewRewardKindLabel(kind as PreviewRewardKind, locale)}
                          </span>
                        ))}
                      </div>
                      <div className="mt-auto flex flex-wrap items-center gap-1.5 pt-2">
                        <Button type="button" tone="secondary" className="px-2 text-[11px]" onClick={() => setDetailId(pattern.id)}>
                          {messages.open}
                        </Button>
                        <Button type="button" className="px-2 text-[11px]" onClick={() => apply(pattern.id)}>
                          {messages.useTemplate}
                        </Button>
                      </div>
                    </Card>
                  </li>
                );
              })}
            </ul>
          </div>
        ))
      )}

      <p className="text-[11px] text-muted">{messages.templateNote}</p>

      <Dialog
        open={detail != null}
        onClose={() => setDetailId(null)}
        title={detail ? `${detail.id} — ${previewTextFor(detail.titles, languageId)}` : messages.templatesTitle}
        size="lg"
        showCloseButton={false}
      >
        {detail && detailConfig ? (
          <div className="space-y-3">
            <div className="flex flex-wrap gap-1">
              <Badge tone="neutral">{previewFamilyLabel(detail.family, locale)}</Badge>
              <Badge tone="info">{messages.templateAxes}</Badge>
              <Badge tone="info">{messages[templatePhase(detail.id)]}</Badge>
              <Badge tone={previewPatternDependency(detail.id) ? "warning" : "success"}>{previewPatternDependency(detail.id) ? messages.templateGated : messages.templateReady}</Badge>
              <span className="self-center text-[11px] text-muted" dir="ltr">
                {detail.axes}
              </span>
            </div>
            <div>
              <p className="text-[11px] font-bold text-muted">{messages.templateDependency}</p>
              <p className="mt-1 text-[11px]">{previewPatternDependency(detail.id) ? previewTextFor(previewPatternDependency(detail.id)!.labels, languageId) : messages.templateDependencyNone}</p>
            </div>
            <div className="grid gap-2 sm:grid-cols-3">
              <p className="rounded-lg bg-secondary/50 p-2 text-[11px]">
                <span className="block font-bold text-muted">{messages.rewardKind}</span>
                {formatCount(detailConfig.rewards.length, messages.templateRewards, locale)}
              </p>
              <p className="rounded-lg bg-secondary/50 p-2 text-[11px]">
                <span className="block font-bold text-muted">{messages.condition}</span>
                {formatCount(previewConditionLeafCount(detailConfig.condition), messages.templateConditionLeaves, locale)}
              </p>
              <p className="rounded-lg bg-secondary/50 p-2 text-[11px]">
                <span className="block font-bold text-muted">{messages.stacking}</span>
                {previewStackingLabel(detailConfig.stacking, locale)}
              </p>
            </div>
            <div>
              <p className="text-[11px] font-bold text-muted">{messages.templateIncludes}</p>
              <ul className="mt-1 space-y-1">
                {detailConfig.rewards.map((reward) => (
                  <li key={reward.id} className="rounded-lg border border-border px-2 py-1 text-[11px]">
                    {previewRewardKindLabel(reward.kind, locale)}
                  </li>
                ))}
              </ul>
            </div>
            <div className="flex flex-wrap justify-end gap-2">
              <Button type="button" tone="secondary" onClick={() => setDetailId(null)}>
                {messages.close}
              </Button>
              <Button type="button" onClick={() => apply(detail.id)}>
                {messages.useTemplate}
              </Button>
            </div>
          </div>
        ) : null}
      </Dialog>
    </section>
  );
}

/** شمارش با قالب پیام؛ در یک تابع کوچک تا هر دو کارت و دیالوگ یکسان بمانند. */
function formatCount(count: number, template: string, locale: PreviewLocale): string {
  return template.replace("{count}", new Intl.NumberFormat(previewCulture(locale)).format(count));
}

/** برای مصرف بیرونی: آیا این الگو پیش‌نویس قابل ساخت دارد. */
export function previewTemplateHasSeed(patternId: string): boolean {
  return previewTemplateSeed(patternId, "probe") !== null;
}
