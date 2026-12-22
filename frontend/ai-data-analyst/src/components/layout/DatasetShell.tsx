import { Link, NavLink, Outlet, useNavigate, useParams } from 'react-router-dom';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { api, keys } from '../../api/endpoints';
import type { DatasetDetail } from '../../api/types';
import { formatBytes, formatDate } from '../../lib/format';
import { Icon, type IconName } from '../ui/Icon';
import { Button, Callout, EmptyState, ErrorState, Skeleton } from '../ui/primitives';
import { StatusBadge } from '../ui/StatusBadge';
import { useToast } from '../ui/Toast';

const tabs: { to: string; label: string; icon: IconName }[] = [
  { to: '', label: 'Overview', icon: 'table' },
  { to: 'analysis', label: 'Analysis', icon: 'chart' },
  { to: 'chat', label: 'Ask & SQL', icon: 'message' },
  { to: 'report', label: 'Report', icon: 'file' },
];

/** Context shared by the dataset pages through the router outlet. */
export interface DatasetOutletContext {
  dataset: DatasetDetail;
}

/**
 * Frame for every dataset page: header, tabs, and the processing gate.
 *
 * While a dataset is still being profiled, the tabs are replaced by a progress panel that polls the
 * status endpoint. Pages below this only render for a completed dataset, so none of them has to
 * handle the not-ready case itself.
 */
export function DatasetShell() {
  const { id = '' } = useParams();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const toast = useToast();

  const status = useQuery({
    queryKey: keys.status(id),
    queryFn: () => api.getStatus(id),
    // Poll until processing reaches a terminal state, then stop.
    refetchInterval: (query) => (query.state.data?.isTerminal ? false : 1000),
  });

  const isComplete = status.data?.processingStatus === 'Completed';

  const dataset = useQuery({
    queryKey: [...keys.dataset(id), status.data?.processingStatus],
    queryFn: () => api.getDataset(id),
    enabled: Boolean(status.data),
  });

  const remove = useMutation({
    mutationFn: () => api.deleteDataset(id),
    onSuccess: async () => {
      await queryClient.invalidateQueries({ queryKey: keys.datasetsRoot });
      await queryClient.invalidateQueries({ queryKey: keys.dashboard });
      toast.success('Dataset deleted', 'The file, its analytical copy and all derived data were removed.');
      navigate('/datasets');
    },
    onError: (error) => toast.error('Could not delete the dataset', error.message),
  });

  if (status.isError) {
    return (
      <div className="page">
        <div className="card">
          <ErrorState error={status.error} onRetry={() => status.refetch()} />
        </div>
      </div>
    );
  }

  if (!status.data || !dataset.data) {
    return (
      <div className="page">
        <Skeleton height={28} width={320} />
        <Skeleton height={18} width={480} />
        <Skeleton height={320} style={{ borderRadius: 14 }} />
      </div>
    );
  }

  const detail = dataset.data;

  const confirmDelete = () => {
    if (window.confirm(`Delete "${detail.fileName}" and everything derived from it? This cannot be undone.`)) {
      remove.mutate();
    }
  };

  return (
    <div className="page">
      <header className="page-header">
        <div>
          <div className="breadcrumb">
            <Link to="/datasets">Datasets</Link>
            <span>/</span>
            <span>{detail.fileName}</span>
          </div>
          <div className="row">
            <h1>{detail.fileName}</h1>
            <StatusBadge status={status.data.processingStatus} />
          </div>
          <p>
            {detail.fileType} · {formatBytes(detail.fileSizeBytes)} · uploaded {formatDate(detail.uploadedAt)}
            {isComplete && ` · ${detail.rowCount.toLocaleString()} rows × ${detail.columnCount} columns`}
          </p>
        </div>
        <div className="page-header-actions">
          <Button variant="danger" icon="trash" onClick={confirmDelete} loading={remove.isPending}>
            Delete
          </Button>
        </div>
      </header>

      {status.data.processingStatus === 'Failed' ? (
        <div className="card">
          <EmptyState
            icon="alert"
            title="This file could not be processed"
            description={status.data.errorMessage ?? 'An unknown error occurred.'}
            action={
              <Button variant="primary" icon="upload" onClick={() => navigate('/dashboard')}>
                Upload another file
              </Button>
            }
          />
        </div>
      ) : !isComplete ? (
        <div className="card">
          <EmptyState
            icon="loader"
            title="Profiling your data"
            description="Reading the file, inferring column types, computing statistics and building a queryable copy. This page updates automatically."
          />
          <div style={{ padding: '0 24px 24px' }}>
            <Callout tone="info">The original file is stored as uploaded and is never modified.</Callout>
          </div>
        </div>
      ) : (
        <>
          <nav className="tabs" aria-label="Dataset sections">
            {tabs.map((tab) => (
              <NavLink
                key={tab.label}
                to={tab.to}
                end={tab.to === ''}
                className={({ isActive }) => `tab${isActive ? ' active' : ''}`}
              >
                <Icon name={tab.icon} />
                {tab.label}
              </NavLink>
            ))}
          </nav>
          <Outlet context={{ dataset: detail } satisfies DatasetOutletContext} />
        </>
      )}
    </div>
  );
}
