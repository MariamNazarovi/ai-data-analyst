using System.Globalization;
using AIDataAnalyst.Application.Abstractions.Sandbox;
using AIDataAnalyst.Application.Configuration;
using AIDataAnalyst.Application.Models.Query;
using Microsoft.Extensions.Options;

namespace AIDataAnalyst.Application.DataProcessing.Sql;

/// <summary>
/// Decides whether a SQL statement may run against a dataset sandbox.
/// </summary>
/// <remarks>
/// <para>
/// This validator is the second of three layers, and it is worth being clear about which one
/// actually carries the weight.
/// </para>
/// <para>
/// The <em>structural</em> layer does the real work: generated SQL never touches the application
/// database. Each dataset lives in its own single-table SQLite file containing nothing but that
/// dataset, opened read-only with <c>PRAGMA query_only</c>. There is no users table to read, no
/// other tenant's data to reach, and no write path to abuse — a statement that somehow defeated
/// every check below would still have nothing to attack.
/// </para>
/// <para>
/// This <em>syntactic</em> layer narrows the surface further: exactly one statement, which must be
/// a SELECT or a CTE ending in one; no comments, since they are never necessary in generated SQL
/// and are the classic way to smuggle tokens past a checker; no statement-modifying keyword
/// anywhere; every function call drawn from an allow-list, which is what keeps
/// <c>load_extension</c> and the file-system functions out; and every table reference resolving to
/// the dataset table or a CTE defined in the same statement.
/// </para>
/// <para>
/// The <em>execution</em> layer then applies a row limit and a timeout, so a valid but expensive
/// query cannot monopolise the process.
/// </para>
/// <para>
/// Rejections name the rule that fired, so the UI can explain a refusal rather than showing a
/// generic failure.
/// </para>
/// </remarks>
public sealed class SqlSafetyValidator : ISqlSafetyValidator
{
    /// <summary>
    /// Keywords that make a statement something other than a read. Any occurrence is a refusal,
    /// including inside a subquery.
    /// </summary>
    private static readonly HashSet<string> ForbiddenKeywords = new(StringComparer.OrdinalIgnoreCase)
    {
        "insert", "update", "delete", "drop", "alter", "truncate", "create", "replace",
        "exec", "execute", "grant", "revoke", "merge", "upsert", "vacuum", "reindex",
        "attach", "detach", "pragma", "analyze", "begin", "commit", "rollback", "savepoint",
        "trigger", "temp", "temporary", "into", "returning", "call", "do", "copy", "load",
        "set", "declare", "shutdown", "backup", "restore", "sp_executesql", "xp_cmdshell"
    };

    /// <summary>
    /// Functions a query may call. An allow-list rather than a block-list, because this is where
    /// the genuinely dangerous surface lives: SQLite exposes <c>load_extension</c>, and builds with
    /// the file-system extension expose <c>readfile</c> and <c>writefile</c>.
    /// </summary>
    private static readonly HashSet<string> AllowedFunctions = new(StringComparer.OrdinalIgnoreCase)
    {
        // Aggregates
        "count", "sum", "avg", "min", "max", "total", "group_concat",
        // Numeric
        "abs", "round", "ceil", "ceiling", "floor", "sqrt", "power", "pow", "exp", "log", "log10",
        "sign", "mod", "random",
        // Text
        "length", "lower", "upper", "trim", "ltrim", "rtrim", "substr", "substring", "replace",
        "instr", "printf", "format", "concat", "concat_ws", "hex", "quote", "char", "unicode",
        // Conditional and null handling
        "coalesce", "ifnull", "nullif", "iif",
        // Type conversion
        "cast", "typeof",
        // Date and time
        "date", "time", "datetime", "julianday", "strftime", "unixepoch",
        // Window functions
        "row_number", "rank", "dense_rank", "percent_rank", "ntile", "lag", "lead",
        "first_value", "last_value", "nth_value", "cume_dist", "over"
    };

    /// <summary>
    /// Keywords that can be followed by an opening parenthesis without being a function call —
    /// <c>IN (</c>, <c>LIMIT (</c>, <c>WHEN (</c> and so on. Without this set, the function check
    /// would refuse valid queries and name a keyword as the offending function.
    /// </summary>
    private static readonly HashSet<string> KeywordsPrecedingParentheses = new(StringComparer.OrdinalIgnoreCase)
    {
        "select", "from", "join", "left", "right", "inner", "outer", "cross", "natural", "full",
        "on", "using", "where", "and", "or", "not", "in", "exists", "is", "like", "glob", "between",
        "escape", "as", "by", "having", "union", "all", "except", "intersect", "distinct",
        "case", "when", "then", "else", "end", "limit", "offset", "values", "with",
        "filter", "window", "partition", "rows", "range", "asc", "desc"
    };

    private readonly QuerySafetyOptions _options;

    public SqlSafetyValidator(IOptions<QuerySafetyOptions> options)
        : this(options.Value)
    {
    }

    public SqlSafetyValidator(QuerySafetyOptions options)
    {
        _options = options;
    }

    public SqlValidationResult Validate(string sql, DatasetSchema schema)
    {
        if (string.IsNullOrWhiteSpace(sql))
        {
            return SqlValidationResult.Invalid("empty", "No SQL statement was supplied.");
        }

        var trimmed = sql.Trim();

        if (trimmed.Length > _options.MaxSqlLength)
        {
            return SqlValidationResult.Invalid(
                "too_long",
                $"The statement is {trimmed.Length} characters; the limit is {_options.MaxSqlLength}.");
        }

        // A single trailing semicolon is conventional and harmless; anything after it is not.
        trimmed = trimmed.TrimEnd(';', ' ', '\t', '\r', '\n');

        var tokens = SqlTokenizer.Tokenize(trimmed);

        if (tokens.Count == 0)
        {
            return SqlValidationResult.Invalid("empty", "No SQL statement was supplied.");
        }

        var structural = CheckStructure(tokens);

        if (structural is not null)
        {
            return structural;
        }

        var keywords = CheckKeywords(tokens);

        if (keywords is not null)
        {
            return keywords;
        }

        var functions = CheckFunctionCalls(tokens);

        if (functions is not null)
        {
            return functions;
        }

        var tables = CheckTableReferences(tokens, schema);

        if (tables is not null)
        {
            return tables;
        }

        return SqlValidationResult.Valid(ApplyRowLimit(trimmed, tokens));
    }

    /// <summary>
    /// Enforces the shape of the statement: no comments, no unterminated literals, balanced
    /// parentheses, exactly one statement, starting with SELECT or WITH.
    /// </summary>
    private SqlValidationResult? CheckStructure(IReadOnlyList<SqlToken> tokens)
    {
        foreach (var token in tokens)
        {
            switch (token.Kind)
            {
                case SqlTokenKind.LineComment:
                case SqlTokenKind.BlockComment:
                    return SqlValidationResult.Invalid(
                        "comment",
                        "Comments are not allowed. They are unnecessary in a generated query and are commonly used " +
                        "to hide additional statements from a validator.");

                case SqlTokenKind.Unterminated:
                    return SqlValidationResult.Invalid(
                        "unterminated_literal",
                        "The statement contains an unterminated string or quoted identifier.");
            }

            if (token.Kind == SqlTokenKind.Punctuation && token.Text == ";")
            {
                return SqlValidationResult.Invalid(
                    "multiple_statements",
                    "Only one statement may be executed. Remove the semicolon and everything after it.");
            }
        }

        var depth = 0;

        foreach (var token in tokens.Where(t => t.Kind == SqlTokenKind.Punctuation))
        {
            if (token.Text == "(")
            {
                depth++;
            }
            else if (token.Text == ")")
            {
                depth--;

                if (depth < 0)
                {
                    return SqlValidationResult.Invalid("unbalanced_parentheses", "Unbalanced parentheses.");
                }
            }
        }

        if (depth != 0)
        {
            return SqlValidationResult.Invalid("unbalanced_parentheses", "Unbalanced parentheses.");
        }

        var first = tokens[0];

        if (first.Is("select"))
        {
            return null;
        }

        if (first.Is("with"))
        {
            if (!_options.AllowCommonTableExpressions)
            {
                return SqlValidationResult.Invalid(
                    "cte_disabled",
                    "Common table expressions are disabled. Start the statement with SELECT.");
            }

            // A recursive CTE can loop indefinitely; the timeout would catch it, but refusing is clearer.
            if (tokens.Count > 1 && tokens[1].Is("recursive"))
            {
                return SqlValidationResult.Invalid(
                    "recursive_cte",
                    "Recursive common table expressions are not allowed.");
            }

            return tokens.Any(t => t.Is("select"))
                ? null
                : SqlValidationResult.Invalid(
                    "not_a_select",
                    "A WITH clause must contain a SELECT statement.");
        }

        return SqlValidationResult.Invalid(
            "not_a_select",
            $"Only read-only SELECT statements are allowed. This statement starts with '{first.Text.ToUpperInvariant()}'.");
    }

    /// <summary>Refuses any keyword that could modify data, schema, or session state.</summary>
    private static SqlValidationResult? CheckKeywords(IReadOnlyList<SqlToken> tokens)
    {
        foreach (var token in tokens.Where(t => t.Kind == SqlTokenKind.Word))
        {
            if (ForbiddenKeywords.Contains(token.Text))
            {
                return SqlValidationResult.Invalid(
                    "forbidden_keyword",
                    $"'{token.Text.ToUpperInvariant()}' is not permitted. Only read-only SELECT queries can be run " +
                    "against a dataset.");
            }
        }

        return null;
    }

    /// <summary>
    /// Every function call must be on the allow-list. A word immediately followed by an opening
    /// parenthesis is a call, which is exactly how the parser sees it too.
    /// </summary>
    private static SqlValidationResult? CheckFunctionCalls(IReadOnlyList<SqlToken> tokens)
    {
        for (var i = 0; i < tokens.Count - 1; i++)
        {
            var token = tokens[i];
            var next = tokens[i + 1];

            if (token.Kind != SqlTokenKind.Word
                || next.Kind != SqlTokenKind.Punctuation
                || next.Text != "(")
            {
                continue;
            }

            if (KeywordsPrecedingParentheses.Contains(token.Text))
            {
                continue;
            }

            if (!AllowedFunctions.Contains(token.Text))
            {
                return SqlValidationResult.Invalid(
                    "forbidden_function",
                    $"The function '{token.Text}' is not on the allow-list of permitted SQL functions.");
            }
        }

        return null;
    }

    /// <summary>
    /// Every table reference must resolve to the dataset table or to a CTE defined in the same
    /// statement. A reference to any other name is refused by name, not left to fail at execution.
    /// </summary>
    private static SqlValidationResult? CheckTableReferences(
        IReadOnlyList<SqlToken> tokens,
        DatasetSchema schema)
    {
        var cteNames = CollectCteNames(tokens);

        for (var i = 0; i < tokens.Count - 1; i++)
        {
            if (!tokens[i].Is("from") && !tokens[i].Is("join"))
            {
                continue;
            }

            var target = tokens[i + 1];

            // A subquery or a parenthesised join is validated by the rest of the token stream.
            if (target.Kind == SqlTokenKind.Punctuation && target.Text == "(")
            {
                continue;
            }

            if (target.Kind is not (SqlTokenKind.Word or SqlTokenKind.QuotedIdentifier))
            {
                return SqlValidationResult.Invalid(
                    "invalid_table_reference",
                    "Expected a table name after FROM or JOIN.");
            }

            var name = target.Text;

            var isDatasetTable = string.Equals(name, schema.TableName, StringComparison.OrdinalIgnoreCase);
            var isCte = cteNames.Contains(name);

            if (!isDatasetTable && !isCte)
            {
                return SqlValidationResult.Invalid(
                    "unknown_table",
                    $"'{name}' is not available. The only table you can query is '{schema.TableName}'.");
            }
        }

        return null;
    }

    /// <summary>
    /// Collects names introduced by a WITH clause, so that referring to them later is not mistaken
    /// for referring to an unknown table.
    /// </summary>
    private static HashSet<string> CollectCteNames(IReadOnlyList<SqlToken> tokens)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (tokens.Count == 0 || !tokens[0].Is("with"))
        {
            return names;
        }

        for (var i = 1; i < tokens.Count - 1; i++)
        {
            if (!tokens[i].Is("as") || tokens[i - 1].Kind is not (SqlTokenKind.Word or SqlTokenKind.QuotedIdentifier))
            {
                continue;
            }

            if (tokens[i + 1].Kind == SqlTokenKind.Punctuation && tokens[i + 1].Text == "(")
            {
                names.Add(tokens[i - 1].Text);
            }
        }

        return names;
    }

    /// <summary>
    /// Applies the row cap. An existing top-level LIMIT is clamped rather than trusted, and a
    /// statement without one gets the default. The limit is applied in SQL rather than by trimming
    /// the result, so the database stops early instead of materialising every row first.
    /// </summary>
    private string ApplyRowLimit(string sql, IReadOnlyList<SqlToken> tokens)
    {
        var limitIndex = -1;

        for (var i = tokens.Count - 1; i >= 0; i--)
        {
            if (tokens[i].Is("limit") && tokens[i].Depth == 0)
            {
                limitIndex = i;
                break;
            }
        }

        if (limitIndex < 0)
        {
            return $"{sql}\nLIMIT {_options.DefaultLimit.ToString(CultureInfo.InvariantCulture)}";
        }

        var valueToken = limitIndex + 1 < tokens.Count ? tokens[limitIndex + 1] : null;

        if (valueToken is not null
            && valueToken.Kind == SqlTokenKind.Number
            && int.TryParse(valueToken.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var limit)
            && limit > 0
            && limit <= _options.MaxRows)
        {
            return sql;
        }

        // Replace the offending clause, keeping everything before it intact.
        var prefix = sql[..tokens[limitIndex].Position].TrimEnd();

        return $"{prefix}\nLIMIT {_options.MaxRows.ToString(CultureInfo.InvariantCulture)}";
    }

    /// <summary>
    /// The rules, in the words the UI shows next to the SQL editor. Kept here so the documentation
    /// and the implementation cannot drift apart.
    /// </summary>
    public static IReadOnlyList<string> DescribeRules() => new[]
    {
        "Only a single SELECT statement (or a WITH clause ending in one) can be executed.",
        "INSERT, UPDATE, DELETE, DROP, ALTER, TRUNCATE, CREATE, EXEC, ATTACH and PRAGMA are refused.",
        "Comments and multiple statements are refused.",
        "Function calls are limited to an allow-list of standard SQL functions.",
        "The only table available is this dataset; the application database is not reachable.",
        "Queries run on a read-only connection with a row limit and a timeout."
    };
}
