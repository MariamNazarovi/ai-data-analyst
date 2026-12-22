import { useOutletContext } from 'react-router-dom';
import type { DatasetOutletContext } from '../components/layout/DatasetShell';
import type { ColumnRole } from '../api/types';
import { formatCompact, formatDuration, formatPercent } from '../lib/format';
import { DataPreviewTable } from '../components/data/DataPreviewTable';
import { Badge, Card, StatCard } from '../components/ui/primitives';

const ROLE_LABELS: Record<ColumnRole, string> = {
  Numeric: 'Numeric',
  Categorical: 'Categorical',
  Temporal: 'Date',
  Boolean: 'True / false',
  FreeText: 'Free text',
  Identifier: 'Identifier',
  Empty: 'Empty',
};

export function DatasetOverviewPage() {
  const { dataset } = useOutletContext<DatasetOutletContext>();
  const overview = dataset.overview;

  return (
    <div className="stack" style={{ gap: 24 }}>
      {overview && (
        <div className="grid grid-stats">
          <StatCard label="Rows" icon="table" value={formatCompact(overview.rowCount)} />
          <StatCard label="Columns" icon="list" value={overview.columnCount} />
          <StatCard
            label="Missing values"
            icon="alert"
            value={formatCompact(overview.missingCells)}
            hint={`${formatPercent(overview.missingPercentage, 2)} of cells`}
          />
          <StatCard
            label="Duplicate rows"
            icon="database"
            value={formatCompact(overview.duplicateRows)}
            hint={`${formatPercent(overview.duplicateRowPercentage, 2)} of rows`}
          />
          <StatCard label="Numeric columns" icon="chart" value={overview.numericColumns} />
          <StatCard label="Categorical columns" icon="list" value={overview.categoricalColumns} />
          <StatCard
            label="Quality score"
            icon="checkCircle"
            value={`${overview.qualityScore.toFixed(0)} / 100`}
            hint={`${overview.qualityIssueCount} issue${overview.qualityIssueCount === 1 ? '' : 's'} found`}
          />
        </div>
      )}

      <Card
        title="Columns"
        description={
          dataset.processingDurationMs !== undefined
            ? `Types inferred from the data, profiled in ${formatDuration(dataset.processingDurationMs)}.`
            : 'Types inferred from the data.'
        }
      >
        <div className="table-wrap">
          <table className="table">
            <thead>
              <tr>
                <th scope="col">#</th>
                <th scope="col">Column</th>
                <th scope="col">Type</th>
                <th scope="col">Role</th>
                <th scope="col" className="num">Missing</th>
                <th scope="col" className="num">Unique values</th>
              </tr>
            </thead>
            <tbody>
              {dataset.columns.map((column) => (
                <tr key={column.sqlName}>
                  <td className="muted">{column.ordinalPosition + 1}</td>
                  <td>
                    <strong>{column.name}</strong>
                  </td>
                  <td className="secondary">{column.dataType}</td>
                  <td>
                    <Badge tone={column.role === 'Numeric' ? 'accent' : 'neutral'}>{ROLE_LABELS[column.role] ?? column.role}</Badge>
                  </td>
                  <td className="num">
                    {column.missingCount === 0 ? (
                      <span className="muted">0</span>
                    ) : (
                      `${column.missingCount.toLocaleString()} (${formatPercent(column.missingPercentage)})`
                    )}
                  </td>
                  <td className="num">{column.uniqueCount.toLocaleString()}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      </Card>

      <Card title="Data" description="Paged, sorted and searched on the server — only the visible page is loaded.">
        <DataPreviewTable datasetId={dataset.id} columns={dataset.columns} />
      </Card>
    </div>
  );
}
