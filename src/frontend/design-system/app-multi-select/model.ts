export type AppMultiSelectOption = {
  value: string;
  label: string;
  searchText?: string;
  disabled?: boolean;
};

export type AppMultiSelectSelectionSummary = {
  selectedCount: number;
  visible: Array<{ value: string; label: string }>;
  hiddenCount: number;
};

/** Case-insensitive filtering without mutating the caller's option collection. */
export function filterAppMultiSelectOptions(
  options: readonly AppMultiSelectOption[],
  search: string,
): AppMultiSelectOption[] {
  const query = search.trim().toLocaleLowerCase();
  if (!query) return [...options];
  return options.filter((option) =>
    `${option.label} ${option.searchText ?? ""}`.toLocaleLowerCase().includes(query),
  );
}

/**
 * Build a bounded summary from the complete selected ID set.
 * Unknown IDs remain part of the count and hidden count; they are never silently dropped.
 */
export function summarizeAppMultiSelectSelection(
  options: readonly AppMultiSelectOption[],
  selectedValues: readonly string[],
  previewLimit = 4,
): AppMultiSelectSelectionSummary {
  const uniqueValues = [...new Set(selectedValues)];
  const labelsByValue = new Map(options.map((option) => [option.value, option.label]));
  const visibleLimit = Number.isFinite(previewLimit) ? Math.max(0, Math.floor(previewLimit)) : 4;
  const visible = uniqueValues.flatMap((value) => {
    const label = labelsByValue.get(value);
    return label === undefined ? [] : [{ value, label }];
  }).slice(0, visibleLimit);

  return {
    selectedCount: uniqueValues.length,
    visible,
    hiddenCount: Math.max(0, uniqueValues.length - visible.length),
  };
}


/** Bulk actions only affect enabled options in the supplied visible scope. */
export function localBulkSelection(options: readonly AppMultiSelectOption[], selected: ReadonlySet<string>) {
  const eligible = [...new Set(options.filter(option => !option.disabled).map(option => option.value))];
  const allSelected = eligible.length > 0 && eligible.every(id => selected.has(id));
  return { eligible, allSelected };
}

export function applyLocalBulkSelection(
  selected: readonly string[], eligible: readonly string[], checked: boolean,
): string[] {
  const next = new Set(selected);
  for (const id of eligible) {
    if (checked) next.add(id);
    else next.delete(id);
  }
  return [...next];
}
