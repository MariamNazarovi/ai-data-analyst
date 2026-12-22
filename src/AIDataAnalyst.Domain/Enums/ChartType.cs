namespace AIDataAnalyst.Domain.Enums;

/// <summary>
/// Chart types the frontend knows how to render. The backend only ever emits a value from this
/// closed set together with structured data — never renderable code from a language model.
/// </summary>
public enum ChartType
{
    Histogram = 0,
    Bar = 1,
    HorizontalBar = 2,
    Line = 3,
    Scatter = 4,
    Pie = 5,
    BoxPlot = 6,
    Heatmap = 7
}
