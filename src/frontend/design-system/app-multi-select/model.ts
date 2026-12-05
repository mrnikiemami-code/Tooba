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
