namespace AIDataAnalyst.Application.Models.Query;

public sealed class QueryColumn
{
    public string Name { get; init; } = string.Empty;

    /// <summary>Declared type as reported by the sandbox, for example <c>REAL</c> or <c>TEXT</c>.</summary>
    public string DataType { get; init; } = "TEXT";
}
