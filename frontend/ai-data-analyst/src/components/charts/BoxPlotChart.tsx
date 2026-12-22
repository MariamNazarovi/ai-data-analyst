import { useState } from 'react';
import type { BoxPlot } from '../../api/types';
import { formatNumber } from '../../lib/format';

const ROW_HEIGHT = 44;
const LABEL_WIDTH = 120;
const PLOT_WIDTH = 560;
const PADDING = 12;

/**
 * Horizontal box plots on a shared axis. Recharts has no box plot, and a hand-drawn SVG is simpler
 * than bending a bar chart into one. The backend only groups columns of comparable magnitude, so a
 * shared axis stays legible.
 */
export function BoxPlotChart({ series }: { series: BoxPlot[] }) {
  const [hovered, setHovered] = useState<number | null>(null);

  const values = series.flatMap((s) => [s.minimum, s.maximum, ...s.outliers]);
  const min = Math.min(...values);
  const max = Math.max(...values);
  const span = max - min || 1;

  const x = (value: number) => LABEL_WIDTH + PADDING + ((value - min) / span) * (PLOT_WIDTH - PADDING * 2);

  const height = series.length * ROW_HEIGHT + 30;
  const width = LABEL_WIDTH + PLOT_WIDTH;
  const ticks = [0, 0.25, 0.5, 0.75, 1].map((t) => min + t * span);

  return (
    <div style={{ overflowX: 'auto' }}>
      <svg viewBox={`0 0 ${width} ${height}`} width="100%" style={{ minWidth: 480 }} role="img" aria-label="Box plots">
        {ticks.map((tick) => (
          <g key={tick}>
            <line x1={x(tick)} x2={x(tick)} y1={0} y2={height - 24} stroke="var(--gridline)" strokeWidth={1} />
            <text x={x(tick)} y={height - 8} textAnchor="middle" fontSize={11} fill="var(--text-muted)">
              {formatNumber(tick)}
            </text>
          </g>
        ))}

        {series.map((box, index) => {
          const centre = index * ROW_HEIGHT + ROW_HEIGHT / 2;
          const isHovered = hovered === index;

          return (
            <g
              key={box.label}
              onMouseEnter={() => setHovered(index)}
              onMouseLeave={() => setHovered(null)}
              style={{ cursor: 'default' }}
            >
              <title>
                {`${box.label}: min ${formatNumber(box.minimum)}, Q1 ${formatNumber(box.q1)}, median ${formatNumber(box.median)}, Q3 ${formatNumber(box.q3)}, max ${formatNumber(box.maximum)} (${box.count} values)`}
              </title>
              {/* Hit area larger than the marks, so hovering a thin whisker still works. */}
              <rect x={0} y={centre - ROW_HEIGHT / 2} width={width} height={ROW_HEIGHT} fill={isHovered ? 'var(--surface-hover)' : 'transparent'} />
              <text x={LABEL_WIDTH - 8} y={centre + 4} textAnchor="end" fontSize={12} fill="var(--text-secondary)">
                {box.label}
              </text>
              <line x1={x(box.minimum)} x2={x(box.maximum)} y1={centre} y2={centre} stroke="var(--text-muted)" strokeWidth={1.5} />
              <line x1={x(box.minimum)} x2={x(box.minimum)} y1={centre - 7} y2={centre + 7} stroke="var(--text-muted)" strokeWidth={1.5} />
              <line x1={x(box.maximum)} x2={x(box.maximum)} y1={centre - 7} y2={centre + 7} stroke="var(--text-muted)" strokeWidth={1.5} />
              <rect
                x={x(box.q1)}
                y={centre - 11}
                width={Math.max(2, x(box.q3) - x(box.q1))}
                height={22}
                rx={4}
                fill="var(--series-1)"
                fillOpacity={0.18}
                stroke="var(--series-1)"
                strokeWidth={1.5}
              />
              <line x1={x(box.median)} x2={x(box.median)} y1={centre - 11} y2={centre + 11} stroke="var(--series-1)" strokeWidth={2.5} />
              {box.outliers.map((value, i) => (
                <circle
                  key={i}
                  cx={x(value)}
                  cy={centre}
                  r={4}
                  fill="var(--series-2)"
                  stroke="var(--surface-raised)"
                  strokeWidth={2}
                />
              ))}
            </g>
          );
        })}
      </svg>
    </div>
  );
}
