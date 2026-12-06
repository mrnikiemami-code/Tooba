/** Pure pagination presentation state; transport and query ownership stay in AppDataGrid. */
export function gridPaginationWindow(page: number, pageSize: number, totalPages: number, total: number) {
  const windowSize = 5;
  let start = Math.max(1, page - Math.floor(windowSize / 2));
  const end = Math.min(totalPages, start + windowSize - 1);
  start = Math.max(1, end - windowSize + 1);
  const pageNumbers: number[] = [];
  for (let current = start; current <= end; current += 1) pageNumbers.push(current);
  return {
    pageNumbers,
    rowFrom: total === 0 ? 0 : (page - 1) * pageSize + 1,
    rowTo: Math.min(page * pageSize, total),
  };
}
