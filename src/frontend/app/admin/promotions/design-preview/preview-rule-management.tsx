"use client";
import { Badge, Button, Card, Field, Input } from "../../../../design-system";
import {
  previewCampaignRules,
  previewLocaleLanguageId,
  previewPattern,
  previewTextFor,
  previewTreeStats,
  type PreviewCampaign,
  type PreviewLocale,
  type PreviewRule,
} from "./preview-model.ts";
import { type PreviewMessages } from "./preview-i18n.ts";


export function PreviewRuleManagement({campaign, selectedRuleId, locale, messages, onSelectRule, onAddRule, onRemoveRule, onDuplicateRule, onRenameRule}: {
 campaign: PreviewCampaign; selectedRuleId: string | null; locale: PreviewLocale; messages: PreviewMessages;
 onSelectRule: (id:string)=>void; onAddRule:()=>void; onRemoveRule:(id:string)=>void; onDuplicateRule:(id:string)=>void; onRenameRule:(id:string,value:string)=>void;
}) {
 const fa=locale==="fa";
 const lang=previewLocaleLanguageId(locale);
 const rules=previewCampaignRules(campaign);
 return (
      <Card className="!p-3">
        <div className="flex flex-wrap items-center justify-between gap-2">
          <div>
            <h3 className="text-sm font-black text-foreground">{messages.rulesTitle}</h3>
            <p className="mt-0.5 text-[11px] text-muted">{messages.rulesSubtitle}</p>
          </div>
          <div className="flex flex-wrap items-center gap-1">
            <Badge tone="neutral">{messages.ruleCount.replace("{count}", String(rules.length))}</Badge>
            <Button type="button" onClick={onAddRule} data-testid="promotion-preview-add-rule">
              {messages.addRule}
            </Button>
          </div>
        </div>
        {rules.length === 0 ? <p className="mt-2 text-[11px] text-muted">{messages.noRules}</p> : null}
        <ul className="mt-2 space-y-1.5">
          {rules.map((rule: PreviewRule, index) => {
            const stats = previewTreeStats(rule.condition);
            const pattern = previewPattern(campaign.patternId);
            const selected = rule.id === selectedRuleId;
            return (
              <li key={rule.id} className={`rounded-lg border p-2 ${selected ? "border-primary bg-primary/5" : "border-border"}`}>
                <div className="grid gap-1.5 sm:grid-cols-[1fr_auto] sm:items-end">
                  <Field id={`rule-name-${rule.id}`} label={`${messages.ruleNameLabel} ${index + 1}`}>
                    <Input value={rule.names ? previewTextFor(rule.names, lang) : ""} placeholder={fa ? "نام قانون" : "Rule name"} onChange={(event) => onRenameRule(rule.id, event.target.value)} />
                  </Field>
                  <div className="flex flex-wrap items-center gap-1">
                    <Button type="button" tone={selected ? "primary" : "secondary"} className="px-2 text-[11px]" aria-pressed={selected} onClick={() => onSelectRule(rule.id)}>
                      {messages.selectRule}
                    </Button>
                    <Button type="button" tone="ghost" className="px-2 text-[11px]" onClick={() => onDuplicateRule(rule.id)}>
                      {messages.duplicateRule}
                    </Button>
                    <Button type="button" tone="ghost" className="px-2 text-[11px] text-danger" disabled={rules.length <= 1} onClick={() => onRemoveRule(rule.id)}>
                      {messages.removeRule}
                    </Button>
                  </div>
                </div>
                <p className="mt-1 text-[11px] text-muted">
                  {pattern ? previewTextFor(pattern.titles, lang) : fa ? "سفارشی" : "Custom"}
                  {" · "}
                  {fa ? `${stats.predicateCount} شرط` : `${stats.predicateCount} conditions`}
                  {" · "}
                  {fa ? `${rule.rewards.length} پاداش` : `${rule.rewards.length} rewards`}
                  {" · "}
                  {selected ? messages.activeRule : ""}
                </p>
              </li>
            );
          })}
        </ul>
      </Card>
 );
}
