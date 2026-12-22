import { Link } from 'react-router-dom';
import { useQuery } from '@tanstack/react-query';
import { api, keys } from '../api/endpoints';
import { formatBytes, formatCompact, formatRelative } from '../lib/format';
import { UploadDropzone } from '../components/upload/UploadDropzone';
import { Callout, Card, EmptyState, ErrorState, SkeletonCards, StatCard } from '../components/ui/primitives';
import { StatusBadge } from '../components/ui/StatusBadge';
import { Icon } from '../components/ui/Icon';

export function DashboardPage() {
  const dashboard = useQuery({ queryKey: keys.dashboard, queryFn: api.dashboard, refetchInterval: 10_000 });

  return (
    <div className="page">
      <header className="page-header">
        <div>
          <h1>Dashboard</h1>
          <p>Upload a dataset to profile it, find quality problems, and ask questions about it in plain language.</p>
        </div>
      </header>

      <UploadDropzone />

      {dashboard.isError ? (
        <div className="card">
          <ErrorState error={dashboard.error} onRetry={() => dashboard.refetch()} />
        </div>
      ) : !dashboard.data ? (
        <SkeletonCards count={4} />
      ) : (
        <>
          <div className="grid grid-stats">
            <StatCard
              label="Datasets"
              icon="database"
              value={formatCompact(dashboard.data.totalDatasets)}
              hint={`${dashboard.data.completedDatasets} ready · ${dashboard.data.processingDatasets} processing`}
            />
            <StatCard label="Rows analysed" icon="table" value={formatCompact(dashboard.data.totalRows)} />
            <StatCard label="AI analyses" icon="sparkles" value={formatCompact(dashboard.data.totalAnalyses)} />
            <StatCard label="Conversations" icon="message" value={formatCompact(dashboard.data.totalConversations)} />
            <StatCard label="Storage" icon="file" value={formatBytes(dashboard.data.totalStorageBytes)} />
          </div>

          {!dashboard.data.aiEnabled && (
            <Callout tone="info" icon="info">
              <strong>Running without a language model.</strong> Profiling, statistics, charts, quality checks, SQL and
              the chat all work — the chat answers with computed results, and analyses are written by the built-in
              statistical generator. Set <code>AI__ApiKey</code> to enable model-written analysis.
            </Callout>
          )}

          <Card
            title="Recent datasets"
            actions={
              <Link to="/datasets" className="small">
                View all
              </Link>
            }
          >
            {dashboard.data.recentDatasets.length === 0 ? (
              <EmptyState
                icon="upload"
                title="No datasets yet"
                description="Drop a CSV or Excel file above to get started. A sample sales dataset ships with the project in samples/sample-sales.csv."
              />
            ) : (
              <div className="table-wrap">
                <table className="table">
                  <thead>
                    <tr>
                      <th scope="col">File</th>
                      <th scope="col">Status</th>
                      <th scope="col" className="num">Rows</th>
                      <th scope="col" className="num">Columns</th>
                      <th scope="col">Uploaded</th>
                    </tr>
                  </thead>
                  <tbody>
                    {dashboard.data.recentDatasets.map((dataset) => (
                      <tr key={dataset.id}>
                        <td>
                          <Link to={`/datasets/${dataset.id}`} className="row" style={{ gap: 6 }}>
                            <Icon name="file" />
                            {dataset.fileName}
                          </Link>
                        </td>
                        <td>
                          <StatusBadge status={dataset.processingStatus} />
                        </td>
                        <td className="num">{dataset.rowCount.toLocaleString()}</td>
                        <td className="num">{dataset.columnCount}</td>
                        <td className="secondary">{formatRelative(dataset.uploadedAt)}</td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            )}
          </Card>
        </>
      )}
    </div>
  );
}
