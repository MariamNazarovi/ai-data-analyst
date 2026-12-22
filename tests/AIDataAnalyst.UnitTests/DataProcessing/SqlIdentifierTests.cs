using AIDataAnalyst.Application.DataProcessing.Parsing;
using Shouldly;

namespace AIDataAnalyst.UnitTests.DataProcessing;

public class SqlIdentifierTests
{
    [Theory]
    [InlineData("Order Date", "order_date")]
    [InlineData("Unit Price ($)", "unit_price")]
    [InlineData("  Revenue  ", "revenue")]
    [InlineData("Café", "cafe")]
    [InlineData("2024 Sales", "c_2024_sales")]
    [InlineData("a--b__c", "a_b_c")]
    public void Sanitise_ProducesASafeIdentifier(string header, string expected)
    {
        SqlIdentifier.Sanitise(header, 0).ShouldBe(expected);
    }

    [Theory]
    [InlineData("\"; DROP TABLE dataset; --")]
    [InlineData("revenue\" OR \"1\"=\"1")]
    [InlineData("col`name")]
    public void Sanitise_ReducesAHostileHeaderToLettersDigitsAndUnderscores(string header)
    {
        var result = SqlIdentifier.Sanitise(header, 0);

        SqlIdentifier.IsSafe(result).ShouldBeTrue(result);
        result.ShouldNotContain("\"");
        result.ShouldNotContain(";");
        result.ShouldNotContain(" ");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("!!!")]
    [InlineData("日本語")]
    public void Sanitise_FallsBackToAPositionalNameWhenNothingUsableRemains(string? header)
    {
        SqlIdentifier.Sanitise(header, 4).ShouldBe("column_5");
    }

    [Fact]
    public void SanitiseAll_MakesDuplicateHeadersUnique()
    {
        var result = SqlIdentifier.SanitiseAll(new[] { "Amount", "amount", "AMOUNT", "Total" });

        result.ShouldBe(new[] { "amount", "amount_2", "amount_3", "total" });
    }

    [Fact]
    public void Sanitise_TruncatesVeryLongHeaders()
    {
        var result = SqlIdentifier.Sanitise(new string('a', 500), 0);

        result.Length.ShouldBeLessThanOrEqualTo(60);
    }

    [Fact]
    public void Quote_WrapsASafeIdentifierInDoubleQuotes()
    {
        SqlIdentifier.Quote("revenue").ShouldBe("\"revenue\"");
    }

    [Theory]
    [InlineData("rev\"enue")]
    [InlineData("a b")]
    [InlineData("1abc")]
    [InlineData("")]
    public void Quote_RefusesAnUnsafeIdentifier(string identifier)
    {
        // Quoting is defence in depth, not the defence. Anything this class did not produce is
        // rejected rather than quoted and trusted.
        Should.Throw<ArgumentException>(() => SqlIdentifier.Quote(identifier));
    }
}
