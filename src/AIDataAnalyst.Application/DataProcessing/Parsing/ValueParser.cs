using System.Globalization;
using System.Text.RegularExpressions;

namespace AIDataAnalyst.Application.DataProcessing.Parsing;

/// <summary>
/// Parses raw cell text into numbers, dates and booleans, tolerating the formatting that real
/// exports contain.
/// </summary>
/// <remarks>
/// Spreadsheet columns arrive as <c>$1,234.56</c>, <c>(890)</c> for negatives, <c>45%</c>, and
/// <c>1.234,56</c> from European locales. A plain <c>double.TryParse</c> rejects all of them, and a
/// column that should be numeric silently becomes text. These rules are deliberately conservative:
/// anything genuinely ambiguous is refused rather than guessed at.
/// </remarks>
public static partial class ValueParser
{
    [GeneratedRegex(@"^-?\d{1,3}(,\d{3})+(\.\d+)?$", RegexOptions.CultureInvariant)]
    private static partial Regex UsGroupedNumberRegex();

    [GeneratedRegex(@"^-?\d{1,3}(\.\d{3})+(,\d+)?$", RegexOptions.CultureInvariant)]
    private static partial Regex EuGroupedNumberRegex();

    [GeneratedRegex(@"^-?\d+,\d+$", RegexOptions.CultureInvariant)]
    private static partial Regex EuDecimalRegex();

    [GeneratedRegex(@"^[+-]?\d+(\.\d+)?([eE][+-]?\d+)?$", RegexOptions.CultureInvariant)]
    private static partial Regex PlainNumberRegex();

    private static readonly char[] CurrencySymbols = { '$', '€', '£', '¥', '₴', '₽', '₩' };

    private static readonly string[] DateFormats =
    {
        "yyyy-MM-dd", "yyyy/MM/dd", "yyyy.MM.dd",
        "dd-MM-yyyy", "dd/MM/yyyy", "dd.MM.yyyy",
        "MM-dd-yyyy", "MM/dd/yyyy", "MM.dd.yyyy",
        "yyyy-MM-ddTHH:mm:ss", "yyyy-MM-ddTHH:mm:ssZ", "yyyy-MM-ddTHH:mm:ss.fff",
        "yyyy-MM-dd HH:mm:ss", "yyyy-MM-dd HH:mm",
        "dd/MM/yyyy HH:mm:ss", "MM/dd/yyyy HH:mm:ss",
        "dd-MMM-yyyy", "d MMM yyyy", "MMM d, yyyy", "MMMM d, yyyy",
        "yyyyMMdd", "yyyy-MM"
    };

    private static readonly HashSet<string> TrueTokens =
        new(StringComparer.OrdinalIgnoreCase) { "true", "yes", "y", "t" };

    private static readonly HashSet<string> FalseTokens =
        new(StringComparer.OrdinalIgnoreCase) { "false", "no", "n", "f" };

    /// <summary>
    /// Attempts to read a number, handling currency symbols, thousands separators, percentages and
    /// accounting-style negatives.
    /// </summary>
    /// <param name="isIntegral">
    /// True when the value has no fractional part and was not written as a percentage, so a column
    /// of whole numbers is classified as an integer rather than a decimal.
    /// </param>
    public static bool TryParseNumber(string? raw, out double value, out bool isIntegral)
    {
        value = 0;
        isIntegral = false;

        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        var text = raw.Trim();
        var isPercentage = false;
        var isNegative = false;

        // Accounting notation: (1,234.00) means -1234.00
        if (text.Length > 2 && text[0] == '(' && text[^1] == ')')
        {
            isNegative = true;
            text = text[1..^1].Trim();
        }

        foreach (var symbol in CurrencySymbols)
        {
            text = text.Replace(symbol.ToString(), string.Empty, StringComparison.Ordinal);
        }

        text = text.Replace(" ", string.Empty, StringComparison.Ordinal)
                   .Replace(" ", string.Empty, StringComparison.Ordinal)
                   .Trim();

        if (text.EndsWith('%'))
        {
            isPercentage = true;
            text = text[..^1].Trim();
        }

        if (text.Length == 0)
        {
            return false;
        }

        // Leading '+' is valid but not always accepted by the grouped-number patterns.
        var normalised = text;

        if (UsGroupedNumberRegex().IsMatch(normalised))
        {
            normalised = normalised.Replace(",", string.Empty, StringComparison.Ordinal);
        }
        else if (EuGroupedNumberRegex().IsMatch(normalised))
        {
            normalised = normalised.Replace(".", string.Empty, StringComparison.Ordinal)
                                   .Replace(',', '.');
        }
        else if (EuDecimalRegex().IsMatch(normalised))
        {
            normalised = normalised.Replace(',', '.');
        }
        else if (!PlainNumberRegex().IsMatch(normalised))
        {
            return false;
        }

        if (!double.TryParse(normalised, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed))
        {
            return false;
        }

        if (double.IsNaN(parsed) || double.IsInfinity(parsed))
        {
            return false;
        }

        if (isNegative)
        {
            parsed = -Math.Abs(parsed);
        }

        isIntegral = !isPercentage
                     && Math.Abs(parsed % 1) < double.Epsilon
                     && !normalised.Contains('.', StringComparison.Ordinal)
                     && !normalised.Contains('e', StringComparison.OrdinalIgnoreCase);

        value = parsed;
        return true;
    }

    public static bool TryParseNumber(string? raw, out double value) =>
        TryParseNumber(raw, out value, out _);

    /// <summary>
    /// Attempts to read a date. Bare numbers are always refused: an order id of <c>20240115</c> is
    /// not a date, and treating it as one would silently reclassify a whole column.
    /// </summary>
    public static bool TryParseDate(string? raw, out DateTime value)
    {
        value = default;

        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        var text = raw.Trim();

        if (text.Length < 6 || text.Length > 40)
        {
            return false;
        }

        // A value that is purely numeric with an optional decimal part is a number, not a date.
        if (PlainNumberRegex().IsMatch(text) && text.Length != 8)
        {
            return false;
        }

        // Anything date-like has a separator; requiring one avoids a long tail of false positives.
        var hasSeparator = text.Any(c => c is '-' or '/' or '.' or ':' or ' ' or 'T');
        var isCompactDate = text.Length == 8 && text.All(char.IsDigit);

        if (!hasSeparator && !isCompactDate)
        {
            return false;
        }

        if (DateTime.TryParseExact(
                text,
                DateFormats,
                CultureInfo.InvariantCulture,
                DateTimeStyles.AllowWhiteSpaces | DateTimeStyles.NoCurrentDateDefault,
                out var exact))
        {
            value = exact;
            return true;
        }

        if (DateTime.TryParse(
                text,
                CultureInfo.InvariantCulture,
                DateTimeStyles.AllowWhiteSpaces | DateTimeStyles.NoCurrentDateDefault,
                out var loose)
            && loose.Year is > 1000 and < 3000)
        {
            value = loose;
            return true;
        }

        return false;
    }

    /// <summary>
    /// Attempts to read a boolean from its textual spellings only.
    /// </summary>
    /// <remarks>
    /// <c>0</c> and <c>1</c> are deliberately not accepted. A column of zeroes and ones is far more
    /// often a numeric flag that people want to sum or average than a boolean, and converting it
    /// would take away those aggregations for no gain.
    /// </remarks>
    public static bool TryParseBoolean(string? raw, out bool value)
    {
        value = false;

        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        var text = raw.Trim();

        if (TrueTokens.Contains(text))
        {
            value = true;
            return true;
        }

        if (FalseTokens.Contains(text))
        {
            value = false;
            return true;
        }

        return false;
    }
}
