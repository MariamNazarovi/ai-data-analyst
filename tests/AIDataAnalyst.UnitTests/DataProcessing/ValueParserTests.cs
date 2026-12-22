using AIDataAnalyst.Application.DataProcessing.Parsing;
using Shouldly;

namespace AIDataAnalyst.UnitTests.DataProcessing;

/// <summary>
/// Covers the formats that real spreadsheet exports contain, and the ones that must be refused.
/// </summary>
/// <remarks>
/// These cases are the difference between a column being profiled as numeric and being silently
/// demoted to text — the kind of failure that produces no error and no statistics, only an empty
/// panel in the UI.
/// </remarks>
public class ValueParserTests
{
    [Theory]
    [InlineData("42", 42d)]
    [InlineData("-17", -17d)]
    [InlineData("0", 0d)]
    [InlineData("3.14", 3.14d)]
    [InlineData("  99  ", 99d)]
    [InlineData("1e3", 1000d)]
    [InlineData("+5", 5d)]
    public void TryParseNumber_ParsesPlainNumbers(string input, double expected)
    {
        ValueParser.TryParseNumber(input, out var value).ShouldBeTrue();
        value.ShouldBe(expected);
    }

    [Theory]
    [InlineData("$1,234.56", 1234.56d)]
    [InlineData("€89.99", 89.99d)]
    [InlineData("£1,000", 1000d)]
    public void TryParseNumber_StripsCurrencySymbolsAndThousandsSeparators(string input, double expected)
    {
        ValueParser.TryParseNumber(input, out var value).ShouldBeTrue();
        value.ShouldBe(expected);
    }

    [Fact]
    public void TryParseNumber_ReadsEuropeanDecimalComma()
    {
        ValueParser.TryParseNumber("1234,56", out var value).ShouldBeTrue();
        value.ShouldBe(1234.56d);
    }

    [Fact]
    public void TryParseNumber_ReadsEuropeanGroupedNumber()
    {
        ValueParser.TryParseNumber("1.234.567,89", out var value).ShouldBeTrue();
        value.ShouldBe(1234567.89d);
    }

    [Fact]
    public void TryParseNumber_TreatsParenthesesAsNegative()
    {
        // Accounting exports write negatives this way, and reading them as positive would flip the
        // sign of every loss in a profit column.
        ValueParser.TryParseNumber("(1,234.00)", out var value).ShouldBeTrue();
        value.ShouldBe(-1234d);
    }

    [Fact]
    public void TryParseNumber_ReadsPercentageAsItsNumericValue()
    {
        ValueParser.TryParseNumber("45%", out var value, out var isIntegral).ShouldBeTrue();
        value.ShouldBe(45d);

        // A percentage is not an integer measure even when it has no decimal part, so the column
        // stays a decimal and keeps its fractional statistics.
        isIntegral.ShouldBeFalse();
    }

    [Theory]
    [InlineData("42", true)]
    [InlineData("42.0", false)]
    [InlineData("42.5", false)]
    [InlineData("1e3", false)]
    public void TryParseNumber_DistinguishesIntegersFromDecimals(string input, bool expectedIntegral)
    {
        ValueParser.TryParseNumber(input, out _, out var isIntegral).ShouldBeTrue();
        isIntegral.ShouldBe(expectedIntegral);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("abc")]
    [InlineData("12abc")]
    [InlineData("1.2.3")]
    [InlineData("--5")]
    [InlineData("NaN")]
    [InlineData("Infinity")]
    public void TryParseNumber_RefusesNonNumbers(string? input)
    {
        ValueParser.TryParseNumber(input, out _).ShouldBeFalse();
    }

    [Theory]
    [InlineData("2024-03-15", 2024, 3, 15)]
    [InlineData("15/03/2024", 2024, 3, 15)]
    [InlineData("2024/03/15", 2024, 3, 15)]
    [InlineData("2024-03-15T14:30:00", 2024, 3, 15)]
    [InlineData("2024-03-15 14:30:00", 2024, 3, 15)]
    [InlineData("15-Mar-2024", 2024, 3, 15)]
    public void TryParseDate_ParsesCommonFormats(string input, int year, int month, int day)
    {
        ValueParser.TryParseDate(input, out var value).ShouldBeTrue();

        value.Year.ShouldBe(year);
        value.Month.ShouldBe(month);
        value.Day.ShouldBe(day);
    }

    [Theory]
    [InlineData("20240115")]
    public void TryParseDate_AcceptsCompactEightDigitDates(string input)
    {
        ValueParser.TryParseDate(input, out var value).ShouldBeTrue();
        value.ShouldBe(new DateTime(2024, 1, 15));
    }

    [Theory]
    [InlineData("12345")]
    [InlineData("2024")]
    [InlineData("1234567")]
    [InlineData("99.5")]
    public void TryParseDate_RefusesBareNumbers(string input)
    {
        // An order id of 12345 is not a date. Accepting it would reclassify a whole identifier
        // column as temporal and produce a nonsensical date range.
        ValueParser.TryParseDate(input, out _).ShouldBeFalse();
    }

    [Theory]
    [InlineData("not a date")]
    [InlineData("")]
    [InlineData("2024-13-45")]
    public void TryParseDate_RefusesInvalidValues(string? input)
    {
        ValueParser.TryParseDate(input, out _).ShouldBeFalse();
    }

    [Theory]
    [InlineData("true", true)]
    [InlineData("TRUE", true)]
    [InlineData("Yes", true)]
    [InlineData("y", true)]
    [InlineData("t", true)]
    [InlineData("false", false)]
    [InlineData("No", false)]
    [InlineData("n", false)]
    [InlineData("f", false)]
    public void TryParseBoolean_ParsesTextualSpellings(string input, bool expected)
    {
        ValueParser.TryParseBoolean(input, out var value).ShouldBeTrue();
        value.ShouldBe(expected);
    }

    [Theory]
    [InlineData("1")]
    [InlineData("0")]
    public void TryParseBoolean_RefusesNumericFlags(string input)
    {
        // A column of ones and zeroes is far more often a numeric flag people want to sum than a
        // boolean, and converting it would take that away for no gain.
        ValueParser.TryParseBoolean(input, out _).ShouldBeFalse();
    }

    [Theory]
    [InlineData("maybe")]
    [InlineData("")]
    [InlineData("2")]
    public void TryParseBoolean_RefusesOtherValues(string? input)
    {
        ValueParser.TryParseBoolean(input, out _).ShouldBeFalse();
    }
}
