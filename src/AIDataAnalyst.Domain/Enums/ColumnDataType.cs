namespace AIDataAnalyst.Domain.Enums;

/// <summary>Physical type inferred for a column while scanning the source file.</summary>
public enum ColumnDataType
{
    /// <summary>Every non-missing value failed every stricter parse attempt.</summary>
    Text = 0,

    /// <summary>Whole numbers that fit in a 64-bit signed integer.</summary>
    Integer = 1,

    /// <summary>Real numbers; also used when a column mixes integers and decimals.</summary>
    Decimal = 2,

    /// <summary>Dates and timestamps.</summary>
    DateTime = 3,

    /// <summary>Two-valued columns such as true/false, yes/no or 0/1.</summary>
    Boolean = 4,

    /// <summary>Column contained no non-missing values at all.</summary>
    Empty = 5
}
