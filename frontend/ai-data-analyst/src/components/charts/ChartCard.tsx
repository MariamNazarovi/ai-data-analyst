import { useState } from 'react';
import type { CellValue, Chart } from '../../api/types';
import { ResultTable } from '../data/ResultTable';
import { Card } from '../ui/primitives';
import { Icon } from '../ui/Icon';
import { ChartRenderer } from './ChartRenderer';

/**
 * Converts a chart back into rows. Every chart has a table twin: it is the accessible equivalent,
 * the answer for anyone who wants exact values, and the fallback when a colour is hard to tell apart.
 */
function toTable(chart: Chart): { columns: string[]; rows: CellValue[][] } {
  if (chart.heatmap) {
    return {
      columns: ['', ...chart.heatmap.xLabels],
      rows: chart.heatmap.yLabels.map((label, i) => [label, ...chart.heatmap!.values[i].map((v) => Number(v.toFixed(3)))]),
    };
  }

  if (chart.boxPlots) {
    return {
      columns: ['Column', 'Min', 'Q1', 'Median', 'Q3', 'Max', 'Values'],
      rows: chart.boxPlots.map((b) => [b.label, b.minimum, b.q1, b.median, b.q3, b.maximum, b.count]),
    };
  }

  if (chart.type === 'Scatter') {
    return {
      columns: [chart.xAxisLabel ?? 'x', chart.yAxisLabel ?? 'y'],
      rows: chart.points.map((p) => [p.x ?? null, p.y ?? null]),
    };
  }

  return {
    columns: [chart.xAxisLabel ?? 'Label', chart.yAxisLabel ?? 'Value'],
    rows: chart.points.map((p) => [p.label ?? '', p.y ?? null]),
  };
}

export function ChartCard({ chart }: { chart: Chart }) {
  const [view, setView] = useState<'chart' | 'table'>('chart');
  const table = view === 'table' ? toTable(chart) : null;

  return (
    <Card
      title={chart.title}
      description={chart.subtitle}
      actions={
        <div className="segmented" role="group" aria-label="Chart view">
          <button className={view === 'chart' ? 'active' : ''} onClick={() => setView('chart')} aria-pressed={view === 'chart'}>
            <Icon name="chart" size={14} />
            <span className="sr-only">Chart</span>
          </button>
          <button className={view === 'table' ? 'active' : ''} onClick={() => setView('table')} aria-pressed={view === 'table'}>
            <Icon name="table" size={14} />
            <span className="sr-only">Table</span>
          </button>
        </div>
      }
    >
      {table ? <ResultTable columns={table.columns} rows={table.rows} maxHeight={280} caption={chart.title} /> : <ChartRenderer chart={chart} />}
      <p className="chart-caption">
        {chart.rationale}
        {chart.isSampled && ' Sampled to keep the chart readable; statistics use every row.'}
      </p>
    </Card>
  );
}
