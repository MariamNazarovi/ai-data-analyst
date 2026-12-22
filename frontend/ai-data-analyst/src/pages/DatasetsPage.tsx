import { useState } from 'react';
import { Link } from 'react-router-dom';
import { keepPreviousData, useQuery } from '@tanstack/react-query';
import { api, keys } from '../api/endpoints';
import type { ProcessingStatus } from '../api/types';
import { formatBytes, formatDate } from '../lib/format';
import { UploadDropzone } from '../components/upload/UploadDropzone';
import { Button, Card, EmptyState, ErrorState, Skeleton } from '../components/ui/primitives';
import { StatusBadge } from '../components/ui/StatusBadge';
import { Icon } from '../components/ui/Icon';

const PAGE_SIZE = 15;

const STATUS_FILTERS: { value: '' | ProcessingStatus; label: string }[] = [
  { value: '', label: 'All statuses' },
  { value: 'Completed', label: 'Ready' },
  { value: 'Processing', label: 'Processing' },
  { value: 'Pending', label: 'Queued' },
  { value: 'Failed', label: 'Failed' },
];

export function DatasetsPage() {
  const [page, setPage] = useState(1);
  const [search, setSearch] = useState('');
  const [status, setStatus] = useState<'' | ProcessingStatus>('');
  const [showUpload, setShowUpload] = useState(false);

  const datasets = useQuery({
    queryKey: keys.datasets(page, PAGE_SIZE, search, status),
    queryFn: () => api.listDatasets(page, PAGE_SIZE, search || undefined, status || undefined),
    placeholderData: keepPreviousData,
    // Keep statuses fresh while anything is still processing.
    refetchInterval: (query) =>
      query.state.data?.items.some((d) => d.processingStatus === 'Pending' || d.processingStatus === 'Processing')
        ? 2000
        : false,
  });

  return (
    <div className="page">
      <header className="page-header">
        <div>
          <h1>Datasets</h1>
          <p>Every file you have uploaded, with its processing status.</p>
        </div>
        <div className="page-header-actions">
          <Button variant="primary" icon="plus" onClick={() => setShowUpload((v) => !v)}>
            Upload dataset
          </Button>
        </div>
      </header>

      {showUpload && <UploadDropzone />}

      <Card>
        <div className="stack">
          <div className="row">
            <div className="input-with-icon" style={{ flex: '1 1 260px', maxWidth: 360 }}>
              <Icon name="search" />
              <input
                className="input"
                type="search"
                placeholder="Search by file name"
                value={search}
                onChange={(event) => {
                  setSearch(event.target.value);
                  setPage(1);
                }}
                aria-label="Search datasets"
              />
            </div>
            <select
              className="select"
              style={{ width: 170 }}
              value={status}
              onChange={(event) => {
                setStatus(event.target.value as '' | ProcessingStatus);
                setPage(1);
              }}
              aria-label="Filter by status"
            >
              {STATUS_FILTERS.map((option) => (
                <option key={option.label} value={option.value}>
                  {option.label}
                </option>
              ))}
            </select>
          </div>

          {datasets.isError ? (
            <ErrorState error={datasets.error} onRetry={() => datasets.refetch()} />
          ) : !datasets.data ? (
            <div className="stack">
              {Array.from({ length: 6 }, (_, i) => (
                <Skeleton key={i} height={36} />
              ))}
            </div>
          ) : datasets.data.items.length === 0 ? (
            <EmptyState
              icon="database"
              title={search || status ? 'No datasets match these filters' : 'No datasets yet'}
              description={search || status ? 'Try a different search or status.' : 'Upload a CSV or Excel file to begin.'}
            />
          ) : (
            <>
              <div className="table-wrap" style={{ opacity: datasets.isPlaceholderData ? 0.6 : 1 }}>
                <table className="table">
                  <thead>
                    <tr>
                      <th scope="col">File</th>
                      <th scope="col">Type</th>
                      <th scope="col">Status</th>
                      <th scope="col" className="num">Rows</th>
                      <th scope="col" className="num">Columns</th>
                      <th scope="col" className="num">Size</th>
                      <th scope="col">Uploaded</th>
                    </tr>
                  </thead>
                  <tbody>
                    {datasets.data.items.map((dataset) => (
                      <tr key={dataset.id}>
                        <td>
                          <Link to={`/datasets/${dataset.id}`}>{dataset.fileName}</Link>
                          {dataset.errorMessage && (
                            <div className="small muted" style={{ whiteSpace: 'normal', maxWidth: 360 }}>
                              {dataset.errorMessage}
                            </div>
                          )}
                        </td>
                        <td className="secondary">{dataset.fileType}</td>
                        <td>
                          <StatusBadge status={dataset.processingStatus} />
                        </td>
                        <td className="num">{dataset.rowCount.toLocaleString()}</td>
                        <td className="num">{dataset.columnCount}</td>
                        <td className="num">{formatBytes(dataset.fileSizeBytes)}</td>
                        <td className="secondary">{formatDate(dataset.uploadedAt)}</td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>

              <div className="pager">
                <span>
                  {datasets.data.totalCount} dataset{datasets.data.totalCount === 1 ? '' : 's'} · page {datasets.data.page} of{' '}
                  {Math.max(1, datasets.data.totalPages)}
                </span>
                <div className="row">
                  <Button size="sm" icon="chevronLeft" disabled={!datasets.data.hasPrevious} onClick={() => setPage((p) => p - 1)}>
                    Previous
                  </Button>
                  <Button size="sm" disabled={!datasets.data.hasNext} onClick={() => setPage((p) => p + 1)}>
                    Next <Icon name="chevronRight" />
                  </Button>
                </div>
              </div>
            </>
          )}
        </div>
      </Card>
    </div>
  );
}
