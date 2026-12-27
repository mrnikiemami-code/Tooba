export type PendingSelectionIntent<T> = { generation: number; pageIds: string[]; desired: string[] };

export function selectionMap<T extends { id: string }>(rows: readonly T[]): { map: Map<string, T>; invalidCount: number } {
  const map = new Map<string, T>();
  let invalidCount = 0;
  for (const row of rows) {
    if (!row || typeof row.id !== "string" || !row.id.trim()) {
      invalidCount += 1;
      continue;
    }
    map.set(row.id, row);
  }
  return { map, invalidCount };
}

export function selectionPageDelta(baseIds: readonly string[], desiredIds: readonly string[], pageIdSet: ReadonlySet<string>) {
  const base = baseIds.filter((id) => pageIdSet.has(id));
  const baseSet = new Set(base);
  const desiredSet = new Set(desiredIds.filter((id) => pageIdSet.has(id)));
  return { add: [...desiredSet].filter((id) => !baseSet.has(id)), remove: base.filter((id) => !desiredSet.has(id)), desired: [...desiredSet] };
}
