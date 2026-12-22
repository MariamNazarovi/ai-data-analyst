using AIDataAnalyst.Application.Ai;
using AIDataAnalyst.Application.Ai.Contracts;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;

namespace AIDataAnalyst.UnitTests.Ai;

/// <summary>
/// Covers the shapes model output actually arrives in, including the broken ones.
/// </summary>
/// <remarks>
/// Every malformed case must come back as a failed result rather than an exception, because the
/// caller's response to a bad model reply is to fall back — not to fail the user's request.
/// </remarks>
public class StructuredResponseParserTests
{
    private readonly StructuredResponseParser _parser = new(NullLogger<StructuredResponseParser>.Instance);

    [Fact]
    public void Parse_ReadsCleanJson()
    {
        var result = _parser.Parse<SqlResponseContract>("{\"sql\":\"SELECT 1\",\"explanation\":\"x\"}");

        result.IsSuccess.ShouldBeTrue();
        result.Value!.Sql.ShouldBe("SELECT 1");
    }

    [Fact]
    public void Parse_UnwrapsAMarkdownCodeFence()
    {
        const string response = "```json\n{\"sql\": \"SELECT 1\"}\n```";

        var result = _parser.Parse<SqlResponseContract>(response);

        result.IsSuccess.ShouldBeTrue();
        result.Value!.Sql.ShouldBe("SELECT 1");
    }

    [Fact]
    public void Parse_IgnoresProseAroundTheJson()
    {
        const string response = "Sure! Here is the plan you asked for:\n{\"intent\": \"count\"}\nLet me know if you need more.";

        var result = _parser.Parse<PlanResponseContract>(response);

        result.IsSuccess.ShouldBeTrue();
        result.Value!.Intent.ShouldBe("count");
    }

    [Fact]
    public void Parse_IsNotConfusedByBracesInsideStrings()
    {
        // A naive brace counter stops at the first closing brace inside the string value.
        const string response = "{\"sql\": \"SELECT '}' AS x\", \"explanation\": \"uses { and }\"}";

        var result = _parser.Parse<SqlResponseContract>(response);

        result.IsSuccess.ShouldBeTrue();
        result.Value!.Sql.ShouldBe("SELECT '}' AS x");
    }

    [Fact]
    public void Parse_HandlesEscapedQuotesInsideStrings()
    {
        const string response = "{\"sql\": \"SELECT \\\"region\\\" FROM dataset\"}";

        var result = _parser.Parse<SqlResponseContract>(response);

        result.IsSuccess.ShouldBeTrue();
        result.Value!.Sql.ShouldBe("SELECT \"region\" FROM dataset");
    }

    [Fact]
    public void Parse_IsCaseInsensitiveAboutPropertyNames()
    {
        var result = _parser.Parse<SqlResponseContract>("{\"SQL\": \"SELECT 1\"}");

        result.IsSuccess.ShouldBeTrue();
        result.Value!.Sql.ShouldBe("SELECT 1");
    }

    [Fact]
    public void Parse_ToleratesTrailingCommas()
    {
        var result = _parser.Parse<SqlResponseContract>("{\"sql\": \"SELECT 1\",}");

        result.IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public void Parse_ReadsNumbersSentAsStrings()
    {
        var result = _parser.Parse<PlanResponseContract>("{\"intent\": \"top_n\", \"limit\": \"10\"}");

        result.IsSuccess.ShouldBeTrue();
        result.Value!.Limit.ShouldBe(10);
    }

    [Fact]
    public void Parse_DefaultsMissingCollectionsToEmpty()
    {
        // A response missing a section should produce an empty section, not a null that crashes
        // whichever code touches it first.
        var result = _parser.Parse<AnalysisResponseContract>("{\"executiveSummary\": \"ok\"}");

        result.IsSuccess.ShouldBeTrue();
        result.Value!.KeyInsights.ShouldNotBeNull();
        result.Value.KeyInsights.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Parse_FailsOnAnEmptyResponse(string? response)
    {
        _parser.Parse<SqlResponseContract>(response).IsFailure.ShouldBeTrue();
    }

    [Fact]
    public void Parse_FailsWhenThereIsNoJsonAtAll()
    {
        var result = _parser.Parse<SqlResponseContract>("I'm sorry, I can't help with that.");

        result.IsFailure.ShouldBeTrue();
        result.Error.ShouldNotBeNullOrWhiteSpace();
    }

    [Fact]
    public void Parse_FailsOnATruncatedResponse()
    {
        // What a response cut off by the output token limit looks like.
        var result = _parser.Parse<AnalysisResponseContract>("{\"executiveSummary\": \"The data shows");

        result.IsFailure.ShouldBeTrue();
    }

    [Fact]
    public void Parse_FailsOnAWrongShapeWithoutThrowing()
    {
        var result = _parser.Parse<PlanResponseContract>("{\"limit\": {\"nested\": true}}");

        result.IsFailure.ShouldBeTrue();
    }

    [Fact]
    public void ExtractJson_ReturnsTheFirstCompleteObject()
    {
        var json = _parser.ExtractJson("prefix {\"a\": {\"b\": 1}} suffix {\"c\": 2}");

        json.ShouldBe("{\"a\": {\"b\": 1}}");
    }

    [Fact]
    public void ExtractJson_ReadsATopLevelArray()
    {
        _parser.ExtractJson("[1, 2, 3]").ShouldBe("[1, 2, 3]");
    }
}
