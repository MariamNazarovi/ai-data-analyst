import type { Heatmap } from '../../api/types';

/**
 * Correlation matrix as a diverging heatmap: blue for negative, red for positive, a neutral grey
 * at zero so "no relationship" reads as absence rather than as a colour of its own.
 *
 * Cells are mixed in OKLab with color-mix, which keeps equal steps of the coefficient looking like
 * equal steps of colour, and uses the theme's own diverging tokens — so the dark theme gets its own
 * poles and midpoint rather than an inverted light palette.
 */
export function CorrelationHeatmap({ heatmap }: { heatmap: Heatmap }) {
  const size = heatmap.xLabels.length;

  if (size === 0) {
    return null;
  }

  const cellColor = (value: number) => {
    const strength = Math.round(Math.min(1, Math.abs(value)) * 100);
    const pole = value >= 0 ? 'var(--div-positive)' : 'var(--div-negative)';

    return `color-mix(in oklab, ${pole} ${strength}%, var(--div-mid))`;
  };

  // Ink flips to white once the fill is dark enough that primary text would lose contrast.
  const inkFor = (value: number) => (Math.abs(value) >= 0.6 ? '#ffffff' : 'var(--text-primary)');

  return (
    <div style={{ overflowX: 'auto' }}>
      <div
        className="heatmap"
        style={{ gridTemplateColumns: `minmax(90px, 140px) repeat(${size}, minmax(40px, 1fr))`, minWidth: 140 + size * 44 }}
        role="table"
        aria-label="Correlation matrix"
      >
        <div role="row" style={{ display: 'contents' }}>
          <div role="columnheader" />
          {heatmap.xLabels.map((label) => (
            <div key={label} role="columnheader" className="heatmap-label heatmap-col-label" title={label}>
              {label}
            </div>
          ))}
        </div>

        {heatmap.yLabels.map((rowLabel, rowIndex) => (
          <div key={rowLabel} role="row" style={{ display: 'contents' }}>
            <div role="rowheader" className="heatmap-label" title={rowLabel}>
              {rowLabel}
            </div>
            {heatmap.values[rowIndex].map((value, columnIndex) => (
              <div
                key={columnIndex}
                role="cell"
                className="heatmap-cell"
                style={{ background: cellColor(value), color: inkFor(value) }}
                title={`${rowLabel} × ${heatmap.xLabels[columnIndex]}: r = ${value.toFixed(3)}`}
              >
                {value.toFixed(2)}
              </div>
            ))}
          </div>
        ))}
      </div>

      <div className="legend-scale" aria-hidden="true">
        <span>−1</span>
        <span className="legend-scale-bar" />
        <span>+1</span>
        <span style={{ marginLeft: 8 }}>Pearson r</span>
      </div>
    </div>
  );
}
