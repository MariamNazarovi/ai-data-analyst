using AIDataAnalyst.Application.Models.Ai;
using AIDataAnalyst.Application.Models.Query;

namespace AIDataAnalyst.Application.Ai.Prompts;

/// <summary>Input to the planner: the question plus the schema it must be answerable against.</summary>
public sealed record QueryPlanningInput(string Question, DatasetSchema Schema);

/// <summary>Input to SQL generation.</summary>
public sealed record SqlGenerationInput(string Question, DatasetSchema Schema);

/// <summary>Input to SQL explanation: the statement, and the result it produced when it ran.</summary>
public sealed record SqlExplanationInput(string Question, string Sql, QueryResult? Result);

/// <summary>
/// Input to answer composition: a question, how it was interpreted, and the real result the query
/// returned. The model writes prose around these numbers; it is never asked to produce them.
/// </summary>
public sealed record AnswerCompositionInput(
    string Question,
    AnalysisPlan Plan,
    string QueryDescription,
    QueryResult Result);
