"use client";

/** S11-A ITEM-SCOPE-REFACTOR — independent rule management (Conditions tab). Stable RuleIds, one active rule. */
import { useState } from "react";
import { Badge, Button, Field, Input, MessageBox, Select } from "../../../../design-system";
import { useRegistryLocale } from "../../../../lib/i18n/locale-context.tsx";
import { promotionPreviewMessagesFor, promotionPreviewText } from "../../../../lib/i18n/promotion-preview-messages.ts";
import type { PreviewCampaign } from "./preview-model.ts";
import {
  previewActiveRule, previewActiveRuleId, previewIsLegacyRuleModel, previewNextRuleId, previewRuleDisplayName, previewRuleList,
} from "./preview-model-rules.ts";

export function PreviewRuleBar({
  campaign, onSetActive, onAdd, onRename, onDuplicate, onDelete,
}: {
  campaign: PreviewCampaign;
  onSetActive: (ruleId: string) => void;
  onAdd: (ruleId: string, name: string) => void;
  onRename: (ruleId: string, name: string) => void;
  onDuplicate: (ruleId: string, name: string) => void;
  onDelete: (ruleId: string) => void;
}) {
  const registry = useRegistryLocale();
  const m = promotionPreviewMessagesFor(registry.locale.culture);
  const [pendingDelete, setPendingDelete] = useState<string | null>(null);
  const legacy = previewIsLegacyRuleModel(campaign);
  const rules = previewRuleList(campaign);
  const active = previewActiveRule(campaign);
  const activeId = previewActiveRuleId(campaign);
  const fmt = new Intl.NumberFormat(registry.locale.culture);

  if (legacy) {
    return (
      <section className="min-w-0 rounded-lg border border-warning/40 bg-warning/5 p-3 text-start" data-testid="promotion-preview-rule-bar" data-legacy="true">
        <h3 className="text-sm font-bold text-foreground">{m.rulesLegacyTitle}</h3>
        <p className="mt-1 text-xs text-warning">{m.rulesLegacyNote}</p>
      </section>
    );
  }

  const addRule = () => {
    const id = previewNextRuleId(campaign);
    const n = rules.length + 1;
    onAdd(id, promotionPreviewText(m.rulesDefaultName, { n: fmt.format(n) }));
  };
  const duplicateRule = () => {
    if (!active) return;
    const id = previewNextRuleId(campaign);
    onDuplicate(active.id, `${previewRuleDisplayName(active)} (${m.rulesCopySuffix})`);
  };
  const deleting = pendingDelete ? rules.find((rule) => rule.id === pendingDelete) : null;

  return (
    <section className="min-w-0 space-y-2 rounded-lg border border-border bg-surface p-3 text-start" data-testid="promotion-preview-rule-bar">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <div className="flex flex-wrap items-center gap-2">
          <h3 className="text-sm font-bold text-foreground">{m.rulesTitle}</h3>
          <Badge tone="neutral">{promotionPreviewText(m.rulesCount, { count: fmt.format(rules.length) })}</Badge>
        </div>
        <div className="flex flex-wrap gap-1">
          <Button type="button" tone="secondary" className="px-2 text-xs" onClick={addRule} data-testid="rule-add">{m.rulesAdd}</Button>
          {active ? (
            <>
              <Button type="button" tone="secondary" className="px-2 text-xs" onClick={duplicateRule} data-testid="rule-duplicate">{m.rulesDuplicate}</Button>
              <Button type="button" tone="ghost" className="px-2 text-xs text-danger" onClick={() => setPendingDelete(active.id)} data-testid="rule-delete">{m.rulesDelete}</Button>
            </>
          ) : null}
        </div>
      </div>
      {rules.length === 0 ? (
        <p className="text-xs text-muted" data-testid="rule-empty">{m.rulesEmpty}</p>
      ) : (
        <div className="grid min-w-0 gap-2 sm:grid-cols-2">
          <Field id="rule-active-select" label={m.rulesActive}>
            <Select value={activeId} data-testid="rule-active-select" onChange={(event) => onSetActive(event.target.value)}>
              {rules.map((rule) => (
                <option key={rule.id} value={rule.id}>{previewRuleDisplayName(rule)} · {rule.id}</option>
              ))}
            </Select>
          </Field>
          {active ? (
            <Field id="rule-name-input" label={m.rulesNameLabel} hint={active.id}>
              <Input value={active.name ?? ""} data-testid="rule-name-input"
                onChange={(event) => onRename(active.id, event.target.value)} />
            </Field>
          ) : null}
        </div>
      )}
      <MessageBox open={pendingDelete !== null} title={m.rulesDeleteTitle} text={m.rulesDeleteHint} testId="rule-delete-confirmation"
        onClose={() => setPendingDelete(null)}
        actions={<>
          <Button type="button" tone="secondary" onClick={() => setPendingDelete(null)}>{m.cancelBenefit}</Button>
          <Button type="button" tone="danger" data-testid="rule-delete-confirm"
            onClick={() => { if (deleting) onDelete(deleting.id); setPendingDelete(null); }}>{m.rulesDeleteConfirm}</Button>
        </>} />
    </section>
  );
}
