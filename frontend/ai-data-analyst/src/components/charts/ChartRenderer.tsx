import {
  Bar,
  BarChart,
  CartesianGrid,
  Cell,
  Legend,
  Line,
  LineChart,
  Pie,
  PieChart,
  ResponsiveContainer,
  Scatter,
  ScatterChart,
  Tooltip,
  XAxis,
  YAxis,
  type TooltipProps,
} from 'recharts';
import type { Chart } from '../../api/types';
import { formatNumber } from '../../lib/format';
import { BoxPlotChart } from './BoxPlotChart';
import { CorrelationHeatmap } from './CorrelationHeatmap';

// Chart styling follows the dataviz spec: one hue for single-series charts, 2px lines, bars capped
// at 24px with a 4px rounded data end, solid hairline gridlines, recessive axes, and a tooltip on
// every mark. Colours are CSS variables, so the theme switch restyles charts with everything else.
const SERIES = ['var(--series-1)', 'var(--series-2)', 'var(--series-3)', 'var(--series-4)', 'var(--series-5)', 'var(--series-6)'];
const AXIS_TICK = { fill: 'var(--text-muted)', fontSize: 11 };
const HEIGHT = 280;

function ChartTooltip({ active, payload, label }: TooltipProps<number, string>) {
  if (!active || !payload || payload.length === 0) {
    return null;
  }

  const point = payload[0];

  return (
    <div className="chart-tooltip">
      {label !== undefined && label !== '' && <div className="chart-tooltip-label">{String(label)}</div>}
      {payload.map((item, index) => (
        <div key={index} className="row" style={{ gap: 6 }}>
          <span className="chart-tooltip-label">{item.name}</span>
          <span className="chart-tooltip-value">{formatNumber(Number(item.value))}</span>
        </div>
      ))}
      {point.payload?.label && label === undefined && <div className="chart-tooltip-label">{String(point.payload.label)}</div>}
    </div>
  );
}

const grid = <CartesianGrid stroke="var(--gridline)" vertical={false} />;

export function ChartRenderer({ chart }: { chart: Chart }) {
  switch (chart.type) {
    case 'Heatmap':
      return chart.heatmap ? <CorrelationHeatmap heatmap={chart.heatmap} /> : null;

    case 'BoxPlot':
      return chart.boxPlots ? <BoxPlotChart series={chart.boxPlots} /> : null;

    case 'Scatter':
      return <ScatterView chart={chart} />;

    case 'Line':
      return <LineView chart={chart} />;

    case 'Pie':
      return <PieView chart={chart} />;

    case 'HorizontalBar':
      return <HorizontalBarView chart={chart} />;

    case 'Histogram':
    case 'Bar':
    default:
      return <ColumnView chart={chart} />;
  }
}

function ColumnView({ chart }: { chart: Chart }) {
  const data = chart.points.map((p) => ({ label: p.label ?? '', value: p.y ?? 0 }));
  const isHistogram = chart.type === 'Histogram';

  return (
    <ResponsiveContainer width="100%" height={HEIGHT}>
      <BarChart data={data} margin={{ top: 8, right: 8, bottom: 8, left: 0 }} barCategoryGap={isHistogram ? 2 : '20%'}>
        {grid}
        <XAxis
          dataKey="label"
          tick={AXIS_TICK}
          tickLine={false}
          axisLine={{ stroke: 'var(--axis)' }}
          interval="preserveStartEnd"
          minTickGap={16}
        />
        <YAxis tick={AXIS_TICK} tickLine={false} axisLine={false} width={56} tickFormatter={(v) => formatNumber(Number(v))} />
        <Tooltip content={<ChartTooltip />} cursor={{ fill: 'var(--surface-hover)' }} />
        <Bar
          dataKey="value"
          name={chart.yAxisLabel ?? 'Value'}
          fill={SERIES[0]}
          radius={[4, 4, 0, 0]}
          maxBarSize={isHistogram ? undefined : 24}
          isAnimationActive={false}
        />
      </BarChart>
    </ResponsiveContainer>
  );
}

function HorizontalBarView({ chart }: { chart: Chart }) {
  const data = chart.points.map((p) => ({ label: p.label ?? '', value: p.y ?? 0 }));
  const height = Math.max(HEIGHT, data.length * 30 + 40);

  return (
    <ResponsiveContainer width="100%" height={height}>
      <BarChart data={data} layout="vertical" margin={{ top: 4, right: 16, bottom: 4, left: 8 }}>
        <CartesianGrid stroke="var(--gridline)" horizontal={false} />
        <XAxis type="number" tick={AXIS_TICK} tickLine={false} axisLine={false} tickFormatter={(v) => formatNumber(Number(v))} />
        <YAxis
          type="category"
          dataKey="label"
          width={140}
          tick={AXIS_TICK}
          tickLine={false}
          axisLine={{ stroke: 'var(--axis)' }}
        />
        <Tooltip content={<ChartTooltip />} cursor={{ fill: 'var(--surface-hover)' }} />
        <Bar
          dataKey="value"
          name={chart.yAxisLabel ?? 'Value'}
          fill={SERIES[0]}
          radius={[0, 4, 4, 0]}
          maxBarSize={24}
          isAnimationActive={false}
        />
      </BarChart>
    </ResponsiveContainer>
  );
}

function LineView({ chart }: { chart: Chart }) {
  const data = chart.points.map((p) => ({ label: p.label ?? '', value: p.y ?? 0 }));

  return (
    <ResponsiveContainer width="100%" height={HEIGHT}>
      <LineChart data={data} margin={{ top: 8, right: 16, bottom: 8, left: 0 }}>
        {grid}
        <XAxis
          dataKey="label"
          tick={AXIS_TICK}
          tickLine={false}
          axisLine={{ stroke: 'var(--axis)' }}
          interval="preserveStartEnd"
          minTickGap={24}
        />
        <YAxis tick={AXIS_TICK} tickLine={false} axisLine={false} width={56} tickFormatter={(v) => formatNumber(Number(v))} />
        <Tooltip content={<ChartTooltip />} cursor={{ stroke: 'var(--axis)', strokeWidth: 1 }} />
        <Line
          type="monotone"
          dataKey="value"
          name={chart.yAxisLabel ?? 'Value'}
          stroke={SERIES[0]}
          strokeWidth={2}
          dot={false}
          activeDot={{ r: 5, stroke: 'var(--surface-raised)', strokeWidth: 2 }}
          isAnimationActive={false}
        />
      </LineChart>
    </ResponsiveContainer>
  );
}

function ScatterView({ chart }: { chart: Chart }) {
  const data = chart.points
    .filter((p) => p.x !== undefined && p.y !== undefined)
    .map((p) => ({ x: p.x as number, y: p.y as number }));

  return (
    <ResponsiveContainer width="100%" height={HEIGHT}>
      <ScatterChart margin={{ top: 8, right: 16, bottom: 20, left: 0 }}>
        <CartesianGrid stroke="var(--gridline)" />
        <XAxis
          type="number"
          dataKey="x"
          name={chart.xAxisLabel ?? 'x'}
          tick={AXIS_TICK}
          tickLine={false}
          axisLine={{ stroke: 'var(--axis)' }}
          tickFormatter={(v) => formatNumber(Number(v))}
          label={{ value: chart.xAxisLabel, position: 'insideBottom', offset: -12, fill: 'var(--text-muted)', fontSize: 11 }}
        />
        <YAxis
          type="number"
          dataKey="y"
          name={chart.yAxisLabel ?? 'y'}
          tick={AXIS_TICK}
          tickLine={false}
          axisLine={false}
          width={56}
          tickFormatter={(v) => formatNumber(Number(v))}
        />
        <Tooltip content={<ChartTooltip />} cursor={{ stroke: 'var(--axis)' }} />
        {/* Semi-transparent points so dense regions read as density rather than a solid block. */}
        <Scatter data={data} fill={SERIES[0]} fillOpacity={0.55} isAnimationActive={false} />
      </ScatterChart>
    </ResponsiveContainer>
  );
}

function PieView({ chart }: { chart: Chart }) {
  // Colour follows the category in its fixed slot order, never its rank, so a category keeps its
  // colour when the data changes.
  const data = chart.points.map((p, index) => ({ label: p.label ?? '', value: p.y ?? 0, fill: SERIES[index % SERIES.length] }));

  return (
    <ResponsiveContainer width="100%" height={HEIGHT}>
      <PieChart>
        <Tooltip content={<ChartTooltip />} />
        <Legend
          verticalAlign="bottom"
          iconType="circle"
          iconSize={8}
          formatter={(value) => <span style={{ color: 'var(--text-secondary)', fontSize: 12 }}>{value}</span>}
        />
        <Pie
          data={data}
          dataKey="value"
          nameKey="label"
          innerRadius="55%"
          outerRadius="80%"
          stroke="var(--surface-raised)"
          strokeWidth={2}
          isAnimationActive={false}
        >
          {data.map((entry) => (
            <Cell key={entry.label} fill={entry.fill} />
          ))}
        </Pie>
      </PieChart>
    </ResponsiveContainer>
  );
}
