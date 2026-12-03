"use client";
import type { ReactNode } from "react";
import { Badge, Button, Card, Field, Input } from "../../../../design-system";
import {
  previewCampaignRules,
  previewLocaleLanguageId,
  previewTextFor,
  previewTreeIssues,
  previewTreeStats,
  type PreviewCampaign,
  type PreviewLocale,
} from "./preview-model.ts";
import type { PreviewMessages } from "./preview-i18n.ts";

type Props = {
  campaign: PreviewCampaign;
  selectedRuleId: string | null;
  locale: PreviewLocale;
  messages: PreviewMessages;
  onSelectRule: (id: string) => void;
  onAddRule?: () => void;
  onRemoveRule?: (id: string) => void;
  onDuplicateRule?: (id: string) => void;
  onRenameRule?: (id: string, value: string) => void;
  children?: ReactNode;
  singleStore?: boolean;
};

/** The Conditions tab owns rule authoring; other tabs can only select a stable RuleId. */
export function PreviewRuleManagement({
  campaign, selectedRuleId, locale, messages, onSelectRule, onAddRule,
  onRemoveRule, onDuplicateRule, onRenameRule, children, singleStore = false,
}: Props) {
  const fa = locale === "fa";
  const lang = previewLocaleLanguageId(locale);
  const rules = previewCampaignRules(campaign);
  const authoring = Boolean(onAddRule && onRemoveRule && onDuplicateRule && onRenameRule);
  const summaries = rules.map(rule => ({
    rule,
    stats: previewTreeStats(rule.condition),
    valid: previewTreeIssues(rule.condition, singleStore).length === 0,
  }));
  const canCreate = summaries.every(row => row.valid);
  const incomplete = fa ? "ابتدا شرایط تمام قوانین موجود را تکمیل کنید." : "Complete the conditions of every existing rule first.";
  const completeLabel = fa ? "شرایط کامل" : "Conditions complete";
  const incompleteLabel = fa ? "شرایط ناقص" : "Conditions incomplete";
  return (
    <section className="min-w-0 space-y-3" aria-label={messages.rulesTitle}>
      <header className="flex flex-wrap items-center gap-2">
        <h3 className="text-base font-semibold text-foreground">{messages.rulesTitle}</h3>
        {authoring ? (
          <Button type="button" onClick={onAddRule} disabled={!canCreate} data-testid="promotion-preview-add-rule">
            {messages.addRule}
          </Button>
        ) : null}
        <span className="ms-auto text-xs text-muted">{messages.ruleCount.replace("{count}", String(rules.length))}</span>
      </header>
      {authoring ? <p className="text-xs text-muted">{messages.rulesSubtitle}</p> : null}
      {authoring && !canCreate ? <p role="status" className="text-xs text-muted">{incomplete}</p> : null}
      {rules.length === 0 ? <p className="text-sm text-muted">{messages.noRules}</p> : null}
      <div className="space-y-3">
        {summaries.map(({rule, stats, valid}, index) => {
          const selected = rule.id === selectedRuleId;
          const name = rule.names ? previewTextFor(rule.names, lang) : "";
          const hasReferences = rule.rewards.length > 0;
          return (
            <Card key={rule.id} className={`min-w-0 !p-3 sm:!p-4 ${selected ? "!border-primary" : ""}`}>
              <div className="flex flex-wrap items-center gap-2">
                <span className="text-sm font-semibold text-foreground">{messages.ruleNameLabel} {index + 1}{name ? ` — ${name}` : ""}</span>
                <Badge tone={valid ? "success" : "warning"}>{valid ? completeLabel : incompleteLabel}</Badge>
                <span className="text-xs text-muted">{stats.predicateCount} {fa ? "شرط" : "conditions"}</span>
                <Button type="button" tone={selected ? "primary" : "secondary"} className="ms-auto" aria-pressed={selected} onClick={() => onSelectRule(rule.id)}>
                  {selected ? messages.activeRule : messages.selectRule}
                </Button>
              </div>
              {authoring && selected ? (
                <div className="mt-3 space-y-3 border-t border-border pt-3">
                  <div className="grid min-w-0 items-end gap-2 sm:grid-cols-[minmax(0,1fr)_auto]">
                    <Field id={`rule-name-${rule.id}`} label={messages.ruleNameLabel}>
                      <Input value={name} placeholder={fa ? "نام قانون" : "Rule name"} onChange={event => onRenameRule?.(rule.id, event.target.value)} />
                    </Field>
                    <div className="flex flex-wrap items-center gap-2">
                      <Button type="button" tone="secondary" disabled={!canCreate} onClick={() => onDuplicateRule?.(rule.id)}>{messages.duplicateRule}</Button>
                      <Button type="button" tone="ghost" className="text-danger" disabled={rules.length <= 1 || hasReferences} onClick={() => onRemoveRule?.(rule.id)}>{messages.removeRule}</Button>
                    </div>
                  </div>
                  {hasReferences ? <p className="text-xs text-muted">{fa ? "این قانون دارای مزایا است؛ حذف آن تا تعیین تکلیف ارجاع‌ها غیرفعال است." : "This rule has benefits; removal is disabled until references are resolved."}</p> : null}
                  {children}
                </div>
              ) : null}
            </Card>
          );
        })}
      </div>
    </section>
  );
}
