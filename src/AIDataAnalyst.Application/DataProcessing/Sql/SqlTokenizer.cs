using System.Text;

namespace AIDataAnalyst.Application.DataProcessing.Sql;

/// <summary>Lexical category of a SQL token.</summary>
public enum SqlTokenKind
{
    Word,
    Number,
    StringLiteral,
    QuotedIdentifier,
    Punctuation,
    LineComment,
    BlockComment,
    Unterminated
}

/// <summary>One token, with the parenthesis nesting depth it appeared at.</summary>
public sealed record SqlToken(SqlTokenKind Kind, string Text, int Depth, int Position)
{
    /// <summary>Case-insensitive keyword comparison, for readability at the call site.</summary>
    public bool Is(string keyword) =>
        Kind == SqlTokenKind.Word && string.Equals(Text, keyword, StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// Splits SQL into tokens while respecting string literals and quoted identifiers.
/// </summary>
/// <remarks>
/// Validating SQL with a plain regular expression over the raw text is how validators get bypassed:
/// a keyword inside a string literal triggers a false rejection, and a keyword split by a comment
/// slips through unnoticed. Tokenising first means the validator reasons about the same units the
/// database does. Comments and unterminated literals are surfaced as tokens rather than skipped, so
/// the validator can refuse them explicitly instead of ignoring them.
/// </remarks>
public static class SqlTokenizer
{
    public static IReadOnlyList<SqlToken> Tokenize(string sql)
    {
        var tokens = new List<SqlToken>();
        var depth = 0;
        var i = 0;

        while (i < sql.Length)
        {
            var c = sql[i];

            if (char.IsWhiteSpace(c))
            {
                i++;
                continue;
            }

            var start = i;

            // Comments are recorded, never skipped: the validator refuses any statement containing one.
            if (c == '-' && i + 1 < sql.Length && sql[i + 1] == '-')
            {
                var end = sql.IndexOf('\n', i);
                end = end < 0 ? sql.Length : end;
                tokens.Add(new SqlToken(SqlTokenKind.LineComment, sql[i..end], depth, start));
                i = end;
                continue;
            }

            if (c == '/' && i + 1 < sql.Length && sql[i + 1] == '*')
            {
                var end = sql.IndexOf("*/", i + 2, StringComparison.Ordinal);
                end = end < 0 ? sql.Length : end + 2;
                tokens.Add(new SqlToken(SqlTokenKind.BlockComment, sql[i..end], depth, start));
                i = end;
                continue;
            }

            if (c == '\'')
            {
                i = ReadDelimited(sql, i, '\'', '\'', out var literal, out var terminated);
                tokens.Add(new SqlToken(
                    terminated ? SqlTokenKind.StringLiteral : SqlTokenKind.Unterminated,
                    literal,
                    depth,
                    start));
                continue;
            }

            if (c is '"' or '`')
            {
                i = ReadDelimited(sql, i, c, c, out var identifier, out var terminated);
                tokens.Add(new SqlToken(
                    terminated ? SqlTokenKind.QuotedIdentifier : SqlTokenKind.Unterminated,
                    identifier,
                    depth,
                    start));
                continue;
            }

            if (c == '[')
            {
                i = ReadDelimited(sql, i, '[', ']', out var identifier, out var terminated);
                tokens.Add(new SqlToken(
                    terminated ? SqlTokenKind.QuotedIdentifier : SqlTokenKind.Unterminated,
                    identifier,
                    depth,
                    start));
                continue;
            }

            if (char.IsLetter(c) || c == '_')
            {
                while (i < sql.Length && (char.IsLetterOrDigit(sql[i]) || sql[i] is '_' or '$'))
                {
                    i++;
                }

                tokens.Add(new SqlToken(SqlTokenKind.Word, sql[start..i], depth, start));
                continue;
            }

            if (char.IsDigit(c))
            {
                while (i < sql.Length && IsNumberContinuation(sql, i))
                {
                    i++;
                }

                tokens.Add(new SqlToken(SqlTokenKind.Number, sql[start..i], depth, start));
                continue;
            }

            if (c == '(')
            {
                depth++;
                tokens.Add(new SqlToken(SqlTokenKind.Punctuation, "(", depth, start));
                i++;
                continue;
            }

            if (c == ')')
            {
                tokens.Add(new SqlToken(SqlTokenKind.Punctuation, ")", depth, start));
                depth--;
                i++;
                continue;
            }

            tokens.Add(new SqlToken(SqlTokenKind.Punctuation, c.ToString(), depth, start));
            i++;
        }

        return tokens;
    }

    /// <summary>
    /// Decides whether a character extends the number being read. Digits, letters (for exponents
    /// and hex) and a decimal point always do; a sign only does straight after an exponent marker,
    /// so <c>1e-5</c> is one token while <c>1-5</c> is three.
    /// </summary>
    private static bool IsNumberContinuation(string sql, int index)
    {
        var c = sql[index];

        if (char.IsLetterOrDigit(c) || c == '.')
        {
            return true;
        }

        return (c is '+' or '-') && (sql[index - 1] is 'e' or 'E');
    }

    /// <summary>
    /// Reads a delimited run, treating a doubled closing delimiter as an escape, which is how both
    /// SQL string literals and quoted identifiers escape their own delimiter.
    /// </summary>
    private static int ReadDelimited(
        string sql,
        int start,
        char open,
        char close,
        out string content,
        out bool terminated)
    {
        var builder = new StringBuilder();
        var i = start + 1;
        terminated = false;

        while (i < sql.Length)
        {
            if (sql[i] == close)
            {
                if (open == close && i + 1 < sql.Length && sql[i + 1] == close)
                {
                    builder.Append(close);
                    i += 2;
                    continue;
                }

                terminated = true;
                i++;
                break;
            }

            builder.Append(sql[i]);
            i++;
        }

        content = builder.ToString();
        return i;
    }
}
