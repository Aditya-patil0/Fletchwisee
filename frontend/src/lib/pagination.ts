/** The number of pages, and `page` brought back into range when a filter leaves fewer pages. */
export function getPageRange(page: number, pageSize: number, total: number) {
  const pageCount = Math.max(1, Math.ceil(total / pageSize));
  const current = Math.min(page, pageCount);
  return { pageCount, current, start: (current - 1) * pageSize };
}
