using AIDataAnalyst.Application.Configuration;
using AIDataAnalyst.Application.DataProcessing.Parsing;
using AIDataAnalyst.Domain.Enums;
using Shouldly;

namespace AIDataAnalyst.UnitTests.DataProcessing;

public class ColumnTypeInferrerTests
{
    private readonly ColumnTypeInferrer _inferrer = new(new DataProcessingOptions(), MissingValuePolicy.Default);

    [Fact]
    public void Infer_ClassifiesWholeNumbersAsIntegerMeasures()
    {
        var result = _inferrer.Infer("Quantity", Repeat("1", "2", "3", "4", "5", "2", "3", "1"));

        result.DataType.ShouldBe(ColumnDataType.Integer);
        result.Role.ShouldBe(ColumnRole.Numeric);
    }

    [Fact]
    public void Infer_ClassifiesAMixOfIntegersAndDecimalsAsDecimal()
    {
        var result = _inferrer.Infer("Price", Repeat("10", "12.5", "9.99", "11"));

        result.DataType.ShouldBe(ColumnDataType.Decimal);
        result.Role.ShouldBe(ColumnRole.Numeric);
    }

    [Fact]
    public void Infer_ToleratesAFewTyposInANumericColumn()
    {
        // Classification is by majority. A column that is 95% numbers is a numeric column with
        // data-quality problems, not a text column — demoting it would lose every statistic.
        var values = Enumerable.Range(1, 95).Select(i => (string?)i.ToString())
            .Concat(new[] { "n/k", "tbc", "??", "error", "-x-" })
            .ToArray();

        var result = _inferrer.Infer("Amount", values);

        result.DataType.ShouldBe(ColumnDataType.Integer);
    }

    [Fact]
    public void Infer_ClassifiesDatesAsTemporal()
    {
        var result = _inferrer.Infer("OrderDate", Repeat("2024-01-15", "2024-02-20", "2024-03-05"));

        result.DataType.ShouldBe(ColumnDataType.DateTime);
        result.Role.ShouldBe(ColumnRole.Temporal);
    }

    [Fact]
    public void Infer_ClassifiesTextualFlagsAsBoolean()
    {
        var result = _inferrer.Infer("Active", Repeat("yes", "no", "Yes", "NO"));

        result.DataType.ShouldBe(ColumnDataType.Boolean);
        result.Role.ShouldBe(ColumnRole.Boolean);
    }

    [Fact]
    public void Infer_KeepsZeroOneColumnsNumeric()
    {
        var result = _inferrer.Infer("Churned", Repeat("0", "1", "0", "0", "1"));

        result.Role.ShouldBe(ColumnRole.Numeric);
    }

    [Fact]
    public void Infer_ClassifiesLowCardinalityTextAsCategorical()
    {
        var values = Enumerable.Range(0, 200).Select(i => (string?)((i % 4) switch
        {
            0 => "North",
            1 => "South",
            2 => "East",
            _ => "West"
        })).ToArray();

        var result = _inferrer.Infer("Region", values);

        result.DataType.ShouldBe(ColumnDataType.Text);
        result.Role.ShouldBe(ColumnRole.Categorical);
        result.UniqueCount.ShouldBe(4);
    }

    [Fact]
    public void Infer_ClassifiesUniqueTextAsAnIdentifier()
    {
        var values = Enumerable.Range(1, 200).Select(i => (string?)$"ORD-{i:D5}").ToArray();

        var result = _inferrer.Infer("OrderId", values);

        result.Role.ShouldBe(ColumnRole.Identifier);
    }

    [Fact]
    public void Infer_ClassifiesAUniqueIntegerColumnNamedLikeAnIdAsAnIdentifier()
    {
        var values = Enumerable.Range(1, 200).Select(i => (string?)i.ToString()).ToArray();

        _inferrer.Infer("customer_id", values).Role.ShouldBe(ColumnRole.Identifier);
    }

    [Fact]
    public void Infer_KeepsAUniqueNumericMeasureNumeric()
    {
        // Every revenue value is distinct, but the name says it is a measure. Treating it as an
        // identifier would remove the column people most want to aggregate.
        var values = Enumerable.Range(1, 200).Select(i => (string?)(i * 13.7).ToString("0.00")).ToArray();

        _inferrer.Infer("Revenue", values).Role.ShouldBe(ColumnRole.Numeric);
    }

    [Fact]
    public void Infer_ClassifiesHighCardinalityTextAsFreeText()
    {
        // Many distinct values but with repeats — too varied to group by, not unique enough to be a key.
        var values = Enumerable.Range(0, 400).Select(i => (string?)$"comment {i % 300}").ToArray();

        _inferrer.Infer("Notes", values).Role.ShouldBe(ColumnRole.FreeText);
    }

    [Theory]
    [InlineData("")]
    [InlineData("NA")]
    [InlineData("null")]
    [InlineData("N/A")]
    public void Infer_ClassifiesAColumnOfMissingMarkersAsEmpty(string marker)
    {
        var result = _inferrer.Infer("Blank", Repeat(marker, marker, marker));

        result.DataType.ShouldBe(ColumnDataType.Empty);
        result.Role.ShouldBe(ColumnRole.Empty);
    }

    [Fact]
    public void Infer_IgnoresMissingMarkersWhenDecidingTheType()
    {
        var result = _inferrer.Infer("Discount", Repeat("0.1", "NA", "0.2", "", "0.05", "null"));

        result.DataType.ShouldBe(ColumnDataType.Decimal);
    }

    private static string?[] Repeat(params string[] values) =>
        Enumerable.Range(0, 10).SelectMany(_ => values).Select(v => (string?)v).ToArray();
}
