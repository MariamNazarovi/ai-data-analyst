import type { CellValue } from '../../api/types';
import { formatCell } from '../../lib/format';

interface ResultTableProps {
  columns: string[];
  rows: CellValue[][];
  maxHeight?: number;
  caption?: string;
}

/** A plain, read-only result grid: numbers right-aligned in tabular figures, nulls shown as nulls. */
export function ResultTable({ columns, rows, maxHeight = 360, caption }: ResultTableProps) {
  return (
    <div className="table-wrap" style={{ maxHeight, overflowY: 'auto' }}>
      <table className="table">
        {caption && <caption className="sr-only">{caption}</caption>}
        <thead>
          <tr>
            {columns.map((column) => (
              <th key={column} scope="col">
                {column}
              </th>
            ))}
          </tr>
        </thead>
        <tbody>
          {rows.map((row, rowIndex) => (
            <tr key={rowIndex}>
              {row.map((value, columnIndex) => (
                <td
                  key={columnIndex}
                  className={value === null ? 'null' : typeof value === 'number' ? 'num' : undefined}
                >
                  {formatCell(value)}
                </td>
              ))}
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}
