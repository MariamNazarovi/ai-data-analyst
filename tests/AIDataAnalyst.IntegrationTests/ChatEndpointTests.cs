using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AIDataAnalyst.Application.Dtos.Chat;
using AIDataAnalyst.IntegrationTests.Infrastructure;
using Shouldly;

namespace AIDataAnalyst.IntegrationTests;

/// <summary>
/// Chat without a language model: the deterministic planner and narrator, end to end.
/// </summary>
[Collection(SampleDatasetCollection.Name)]
public class ChatEndpointTests
{
    private readonly SampleDatasetFixture _fixture;
    private HttpClient Client => _fixture.Client;
    private string ChatUrl => $"/api/datasets/{_fixture.DatasetId}/chat";

    public ChatEndpointTests(SampleDatasetFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task Ask_AnswersWithTheFigureTheQueryActuallyReturned()
    {
        var response = await Ask("What is the average revenue?");

        response.ExecutedSql.ShouldNotBeNullOrWhiteSpace();
        response.ExecutedSql.ShouldContain("AVG(\"revenue\")");
        response.Result.ShouldNotBeNull();
        response.GeneratedBy.ShouldBe("Heuristic");

        // The number in the prose must be the number in the result — which must be the number in
        // the file. That chain is the whole grounding guarantee, checked from both ends.
        var fromQuery = ((JsonElement)response.Result.Rows[0][0]!).GetDouble();
        var fromFile = ReadRevenueColumn().Average();

        fromQuery.ShouldBe(fromFile, 0.001);
        response.Answer.ShouldContain(fromQuery.ToString("N2", CultureInfo.InvariantCulture));
    }

    [Fact]
    public async Task Ask_RanksCategoriesByTotalRevenue()
    {
        var response = await Ask("Which category has the highest total revenue?");

        response.ExecutedSql!.ShouldContain("GROUP BY \"category\"");
        response.ExecutedSql!.ShouldContain("DESC");
        response.Result!.RowCount.ShouldBe(5);

        var totals = response.Result.Rows.Select(r => ((JsonElement)r[1]!).GetDouble()).ToArray();
        totals.ShouldBe(totals.OrderByDescending(t => t).ToArray());
    }

    [Fact]
    public async Task Ask_AnswersQualityQuestionsFromTheProfileWithoutSql()
    {
        var response = await Ask("Are there any data quality problems?");

        response.ExecutedSql.ShouldBeNull();
        response.Answer.ShouldContain("duplicate");
        response.Answer.ShouldContain("Region");
    }

    [Fact]
    public async Task Ask_ExplainsCorrelationsWithTheCausationCaveat()
    {
        var response = await Ask("Which columns are most correlated?");

        response.Answer.ShouldContain("Revenue");
        response.Answer.ShouldContain("not causation");
    }

    [Fact]
    public async Task Ask_ReportsOutliers()
    {
        var response = await Ask("What are the biggest outliers?");

        response.Answer.ShouldContain("Revenue");
        response.Answer.ShouldContain("interquartile");
    }

    [Fact]
    public async Task Ask_SaysWhenAQuestionCannotBeAnswered()
    {
        var response = await Ask("What will the weather be tomorrow?");

        response.ExecutedSql.ShouldBeNull();
        response.Result.ShouldBeNull();
        response.Answer.ShouldContain("column");
    }

    [Fact]
    public async Task Ask_PersistsTheConversationWithItsAuditTrail()
    {
        var first = await Ask("How many orders are there?");
        var second = await Ask("What is the total revenue?", first.ConversationId);

        second.ConversationId.ShouldBe(first.ConversationId);

        var conversation = await Client.GetDataAsync<ConversationDetailDto>(
            $"{ChatUrl}/conversations/{first.ConversationId}");

        conversation.Messages.Count.ShouldBe(4);
        conversation.Messages.Select(m => m.Role).ShouldBe(new[] { "User", "Assistant", "User", "Assistant" });
        conversation.Messages[1].ExecutedSql.ShouldNotBeNullOrWhiteSpace();
        conversation.Messages[1].Result.ShouldNotBeNull();
        conversation.Title.ShouldBe("How many orders are there?");

        var list = await Client.GetDataAsync<List<ConversationSummaryDto>>($"{ChatUrl}/conversations");
        list.ShouldContain(c => c.Id == first.ConversationId && c.MessageCount == 4);
    }

    [Fact]
    public async Task Ask_RefusesAConversationFromAnotherDataset()
    {
        var response = await Client.PostAsJsonAsync(
            ChatUrl,
            new ChatRequestDto { Question = "average revenue", ConversationId = Guid.NewGuid() });

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Ask_RefusesAnEmptyQuestion()
    {
        var response = await Client.PostAsJsonAsync(ChatUrl, new ChatRequestDto { Question = "" });

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        var envelope = await response.ReadEnvelopeAsync();
        envelope.Success.ShouldBeFalse();
        envelope.ValidationErrors!.ShouldContainKey("question");
    }

    [Fact]
    public async Task Suggestions_UseTheDatasetsOwnColumns()
    {
        var suggestions = await Client.GetDataAsync<List<string>>($"{ChatUrl}/suggestions");

        suggestions.ShouldContain(s => s.Contains("Revenue") || s.Contains("Quantity"));
        suggestions.ShouldContain("Are there any data quality problems?");
    }

    private async Task<ChatResponseDto> Ask(string question, Guid? conversationId = null) =>
        await Client.PostDataAsync<ChatResponseDto>(
            ChatUrl,
            new ChatRequestDto { Question = question, ConversationId = conversationId });

    private static double[] ReadRevenueColumn() =>
        File.ReadLines(ApiClientExtensions.SampleSalesPath)
            .Skip(1)
            .Select(line => line.Split(','))
            // Product and Region can be quoted and contain no commas in this file, so field 8 is
            // stable except for quoted "North " values, which add no commas either.
            .Select(fields => double.Parse(fields[8], CultureInfo.InvariantCulture))
            .ToArray();
}
