import { utils, writeFile } from 'xlsx';

// WO-2026-12 W-4: the office action tracker's Excel file. The widget loads this module with `import()` on the click, never
// with the dashboard; it imports xlsx by name, as the other pages do (W-2's project-table-export) — `import('xlsx')`
// itself would keep the whole library in the xlsx chunk those pages load.

/** Writes `rows` (the header first) as the sheet "Office actions" of a new workbook and downloads it as `fileName`. */
export function writeOfficeTrackerXlsx(rows: (string | number)[][], fileName: string): void {
  const book = utils.book_new();
  utils.book_append_sheet(book, utils.aoa_to_sheet(rows), 'Office actions');
  writeFile(book, fileName);
}
