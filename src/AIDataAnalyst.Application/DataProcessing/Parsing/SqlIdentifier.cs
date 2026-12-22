using System.Globalization;
using System.Text;

namespace AIDataAnalyst.Application.DataProcessing.Parsing;

/// <summary>
/// Converts arbitrary spreadsheet headers into safe SQL identifiers.
/// </summary>
/// <remarks>
/// Headers in the wild contain spaces, punctuation, newlines, non-Latin scripts, quotes and
/// occasionally a deliberate <c>"; DROP TABLE</c>. Rather than trusting quoting to contain that,
/// every header is reduced here to a conservative character set before it is ever put near SQL —
/// so even the quoting is defence in depth rather than the only line.
/// </remarks>
public static class SqlIdentifier
{
    private const int MaxLength = 60;

    /// <summary>
    /// Produces a safe identifier from a header, guaranteed non-empty and matching
    /// <c>[A-Za-z_][A-Za-z0-9_]*</c>.
    /// </summary>
    public static string Sanitise(string? header, int ordinal)
    {
        var fallback = FormattableString.Invariant($"column_{ordinal + 1}");

        if (string.IsNullOrWhiteSpace(header))
        {
            return fallback;
        }

        var builder = new StringBuilder(header.Length);
        var lastWasUnderscore = false;

        foreach (var raw in header.Trim().Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(raw) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            if (char.IsLetterOrDigit(raw) && raw < 128)
            {
                builder.Append(char.ToLowerInvariant(raw));
                lastWasUnderscore = false;
            }
            else if (!lastWasUnderscore && builder.Length > 0)
            {
                builder.Append('_');
                lastWasUnderscore = true;
            }
        }

        var result = builder.ToString().Trim('_');

        if (result.Length == 0)
        {
            return fallback;
        }

        if (char.IsDigit(result[0]))
        {
            result = "c_" + result;
        }

        if (result.Length > MaxLength)
        {
            result = result[..MaxLength].TrimEnd('_');
        }

        return result.Length == 0 ? fallback : result;
    }

    /// <summary>
    /// Sanitises a whole header row, appending numeric suffixes so the result is unique. Duplicate
    /// headers are common in exported spreadsheets and would otherwise collide into one column.
    /// </summary>
    public static IReadOnlyList<string> SanitiseAll(IReadOnlyList<string> headers)
    {
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<string>(headers.Count);

        for (var i = 0; i < headers.Count; i++)
        {
            var candidate = Sanitise(headers[i], i);
            var unique = candidate;
            var suffix = 2;

            while (!used.Add(unique))
            {
                unique = FormattableString.Invariant($"{candidate}_{suffix++}");
            }

            result.Add(unique);
        }

        return result;
    }

    /// <summary>
    /// Quotes an identifier for use in SQL. Only accepts identifiers this class produced; anything
    /// else throws rather than being quoted and hoped for.
    /// </summary>
    public static string Quote(string identifier)
    {
        if (!IsSafe(identifier))
        {
            throw new ArgumentException(
                $"Refusing to quote unsafe identifier '{identifier}'.",
                nameof(identifier));
        }

        return $"\"{identifier}\"";
    }

    public static bool IsSafe(string? identifier)
    {
        if (string.IsNullOrEmpty(identifier) || identifier.Length > MaxLength + 8)
        {
            return false;
        }

        if (!char.IsLetter(identifier[0]) && identifier[0] != '_')
        {
            return false;
        }

        return identifier.All(c => char.IsLetterOrDigit(c) && c < 128 || c == '_');
    }
}
