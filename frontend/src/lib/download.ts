// Files are made in the browser; nothing is sent anywhere.

/** Downloads `data` as a JSON file. */
export function downloadJson(fileName: string, data: unknown): void {
  downloadFile(fileName, JSON.stringify(data, null, 2), 'application/json');
}

/**
 * Downloads a table as a CSV file. Only for numbers and our own labels: it does not protect
 * against text typed by users that a spreadsheet would run as a formula.
 */
export function downloadCsv(fileName: string, rows: (string | number)[][]): void {
  const quote = (cell: string | number) =>
    /[",\n]/.test(String(cell)) ? `"${String(cell).replace(/"/g, '""')}"` : cell;
  downloadFile(fileName, rows.map((row) => row.map(quote).join(',')).join('\n'), 'text/csv');
}

function downloadFile(fileName: string, content: string, type: string): void {
  const blob = new Blob([content], { type });
  const url = URL.createObjectURL(blob);
  const link = document.createElement('a');
  link.href = url;
  link.download = fileName;
  document.body.appendChild(link);
  link.click();
  link.remove();
  URL.revokeObjectURL(url);
}
