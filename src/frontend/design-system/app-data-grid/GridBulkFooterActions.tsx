import type { GridBulkAction } from "../data-grid/types";

export function GridBulkFooterActions<T>({ actions, selected }: { actions: GridBulkAction<T>[]; selected: T[] }) {
  if (!actions.length || !selected.length) return null;
  return <div className="mt-3 flex flex-wrap gap-2">
    {actions.filter(action => action.isAvailable(selected)).map(action => (
      <button key={action.id} type="button" className="rounded-ds border border-border bg-surface px-3 py-2 text-sm"
        onClick={() => void action.execute(selected)}>{action.label}</button>
    ))}
  </div>;
}
