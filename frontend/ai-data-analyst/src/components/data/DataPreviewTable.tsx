import { useEffect, useState } from 'react';
import { keepPreviousData, useQuery } from '@tanstack/react-query';
import { api, keys, type PreviewParams } from '../../api/endpoints';
import type { ColumnInfo } from '../../api/types';
import { formatCell } from '../../lib/format';
import { Icon } from '../ui/Icon';
import { Button, ErrorState, Skeleton } from '../ui/primitives';

const PAGE_SIZES = [25, 50, 100];

/** Debounces a value so typing in the search box does not fire a request per keystroke. */
function useDebounced<T>(value: T, delayMs: number): T {
  const [debounced, setDebounced] = useState(value);

  useEffect(() => {
    const handle = window.setTimeout(() => setDebounced(value), delayMs);
    return () => window.clearTimeout(handle);
  }, [value, delayMs]);

  return debounced;
}

/**
 * The raw-data browser. Paging, sorting and searching all happen in the database — the browser
 * only ever holds one page, so a million-row file browses the same as a hundred-row one.
 */
export function DataPreviewTable({ datasetId, columns }: { datasetId: string; columns: ColumnInfo[] }) {
  const [page, setPage] = useState(1);
  const [pageSize, setPageSize] = useState(25);
  const [search, setSearch] = useState('');
  const [sortColumn, setSortColumn] = useState<string | undefined>();
  const [sortDescending, setSortDescending] = useState(false);

  const debouncedSearch = useDebounced(search.trim(), 300);

  const params: PreviewParams = {
    page,
    pageSize,
    search: debouncedSearch || undefined,
    sortColumn,
    sortDescending,
  };

  const preview = useQuery({
    queryKey: keys.preview(datasetId, params),
    queryFn: () => api.getPreview(datasetId, params),
    // Keep showing the current page while the next loads, instead of flashing a skeleton.
    placeholderData: keepPreviousData,
  });

  // A new search or sort starts from the first page.
  useEffect(() => setPage(1), [debouncedSearch, sortColumn, sortDescending, pageSize]);

  const toggleSort = (columnName: string) => {
    if (sortColumn !== columnName) {
      setSortColumn(columnName);
      setSortDescending(false);
    } else if (!sortDescending) {
      setSortDescending(true);
    } else {
      setSortColumn(undefined);
      setSortDescending(false);
    }
  };

  // The preview returns SQL column names; map them back to the headers the user uploaded.
  const displayName = (sqlName: string) => columns.find((c) => c.sqlName === sqlName)?.name ?? sqlName;

  return (
    <div className="stack">
      <div className="row">
        <div className="input-with-icon" style={{ flex: '1 1 260px', maxWidth: 360 }}>
          <Icon name="search" />
          <input
            className="input"
            type="search"
            placeholder="Search all columns"
            value={search}
            onChange={(event) => setSearch(event.target.value)}
            aria-label="Search rows"
          />
        </div>
        <span className="spacer" />
        <label className="row small secondary">
          Rows per page
          <select
            className="select"
            style={{ width: 80, height: 32 }}
            value={pageSize}
            onChange={(event) => setPageSize(Number(event.target.value))}
          >
            {PAGE_SIZES.map((size) => (
              <option key={size} value={size}>
                {size}
              </option>
            ))}
          </select>
        </label>
      </div>

      {preview.isError ? (
        <ErrorState error={preview.error} onRetry={() => preview.refetch()} />
      ) : !preview.data ? (
        <div className="stack">
          {Array.from({ length: 8 }, (_, i) => (
            <Skeleton key={i} height={30} />
          ))}
        </div>
      ) : (
        <>
          <div className="table-wrap" style={{ maxHeight: 520, overflowY: 'auto', opacity: preview.isPlaceholderData ? 0.6 : 1 }}>
            <table className="table">
              <caption className="sr-only">Dataset rows, page {preview.data.page}</caption>
              <thead>
                <tr>
                  {preview.data.columns.map((sqlName) => {
                    const name = displayName(sqlName);
                    const active = sortColumn === name;

                    return (
                      <th
                        key={sqlName}
                        scope="col"
                        aria-sort={active ? (sortDescending ? 'descending' : 'ascending') : 'none'}
                      >
                        <button className="th-sort" onClick={() => toggleSort(name)}>
                          {name}
                          <Icon name="sort" size={12} style={{ opacity: active ? 1 : 0.35 }} />
                        </button>
                      </th>
                    );
                  })}
                </tr>
              </thead>
              <tbody>
                {preview.data.rows.length === 0 ? (
                  <tr>
                    <td colSpan={preview.data.columns.length} className="null">
                      No rows match “{debouncedSearch}”.
                    </td>
                  </tr>
                ) : (
                  preview.data.rows.map((row, rowIndex) => (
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
                  ))
                )}
              </tbody>
            </table>
          </div>

          <div className="pager">
            <span>
              {preview.data.totalRows.toLocaleString()} row{preview.data.totalRows === 1 ? '' : 's'}
              {debouncedSearch && ' matching'} · page {preview.data.page} of {Math.max(1, preview.data.totalPages)}
            </span>
            <div className="row">
              <Button
                size="sm"
                icon="chevronLeft"
                disabled={page <= 1}
                onClick={() => setPage((p) => Math.max(1, p - 1))}
              >
                Previous
              </Button>
              <Button
                size="sm"
                disabled={page >= preview.data.totalPages}
                onClick={() => setPage((p) => p + 1)}
              >
                Next <Icon name="chevronRight" />
              </Button>
            </div>
          </div>
        </>
      )}
    </div>
  );
}
