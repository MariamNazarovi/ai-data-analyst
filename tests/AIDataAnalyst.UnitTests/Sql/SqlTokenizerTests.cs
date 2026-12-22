using AIDataAnalyst.Application.DataProcessing.Sql;
using Shouldly;

namespace AIDataAnalyst.UnitTests.Sql;

public class SqlTokenizerTests
{
    [Fact]
    public void Tokenize_SplitsKeywordsIdentifiersAndPunctuation()
    {
        var tokens = SqlTokenizer.Tokenize("SELECT a, b FROM t");

        tokens.Select(t => t.Text).ShouldBe(new[] { "SELECT", "a", ",", "b", "FROM", "t" });
    }

    [Fact]
    public void Tokenize_KeepsAStringLiteralAsOneToken()
    {
        var tokens = SqlTokenizer.Tokenize("WHERE x = 'a ; DROP b'");

        var literal = tokens.Single(t => t.Kind == SqlTokenKind.StringLiteral);
        literal.Text.ShouldBe("a ; DROP b");

        // The semicolon and the DROP are inside the literal, so neither appears as a token of its own.
        tokens.ShouldNotContain(t => t.Kind == SqlTokenKind.Punctuation && t.Text == ";");
        tokens.ShouldNotContain(t => t.Kind == SqlTokenKind.Word && t.Text == "DROP");
    }

    [Fact]
    public void Tokenize_UnescapesDoubledQuotesInsideALiteral()
    {
        var tokens = SqlTokenizer.Tokenize("SELECT 'it''s'");

        tokens.Single(t => t.Kind == SqlTokenKind.StringLiteral).Text.ShouldBe("it's");
    }

    [Theory]
    [InlineData("\"my column\"", "my column")]
    [InlineData("[my column]", "my column")]
    [InlineData("`my column`", "my column")]
    public void Tokenize_ReadsEveryQuotedIdentifierStyle(string input, string expected)
    {
        var token = SqlTokenizer.Tokenize(input).Single();

        token.Kind.ShouldBe(SqlTokenKind.QuotedIdentifier);
        token.Text.ShouldBe(expected);
    }

    [Fact]
    public void Tokenize_ReportsCommentsRatherThanSkippingThem()
    {
        var tokens = SqlTokenizer.Tokenize("SELECT 1 -- hidden\n/* also hidden */");

        tokens.ShouldContain(t => t.Kind == SqlTokenKind.LineComment);
        tokens.ShouldContain(t => t.Kind == SqlTokenKind.BlockComment);
    }

    [Fact]
    public void Tokenize_FlagsAnUnterminatedLiteral()
    {
        var tokens = SqlTokenizer.Tokenize("SELECT 'open");

        tokens.ShouldContain(t => t.Kind == SqlTokenKind.Unterminated);
    }

    [Fact]
    public void Tokenize_TracksParenthesisDepth()
    {
        var tokens = SqlTokenizer.Tokenize("SELECT (SELECT x) LIMIT 5");

        tokens.Single(t => t.Text == "x").Depth.ShouldBe(1);
        tokens.Single(t => t.Text == "LIMIT").Depth.ShouldBe(0);
    }

    [Fact]
    public void Tokenize_ReadsNumbersIncludingExponents()
    {
        var tokens = SqlTokenizer.Tokenize("SELECT 1.5e10, 42");

        tokens.Where(t => t.Kind == SqlTokenKind.Number).Select(t => t.Text)
            .ShouldBe(new[] { "1.5e10", "42" });
    }
}
