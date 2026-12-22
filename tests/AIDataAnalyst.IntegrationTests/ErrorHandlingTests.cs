using System.Net;
using System.Net.Http.Json;
using System.Text;
using AIDataAnalyst.Application.Dtos.Chat;
using AIDataAnalyst.IntegrationTests.Infrastructure;
using Shouldly;

namespace AIDataAnalyst.IntegrationTests;

/// <summary>
/// Every failure comes back in the same envelope, with no internals exposed.
/// </summary>
public class ErrorHandlingTests : IDisposable
{
    private readonly ApiFactory _factory = new();
    private readonly HttpClient _client;

    public ErrorHandlingTests()
    {
        _client = _factory.CreateClient();
    }

    public void Dispose()
    {
        _client.Dispose();
        _factory.Dispose();
    }

    [Fact]
    public async Task UnknownDataset_ReturnsNotFoundInTheStandardEnvelope()
    {
        var response = await _client.GetAsync($"/api/datasets/{Guid.NewGuid()}");

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);

        var envelope = await response.ReadEnvelopeAsync();
        envelope.Success.ShouldBeFalse();
        envelope.ErrorCode.ShouldBe("not_found");
        envelope.TraceId.ShouldNotBeNullOrWhiteSpace();
    }

    [Theory]
    [InlineData("/api/datasets/{0}/profile")]
    [InlineData("/api/datasets/{0}/statistics")]
    [InlineData("/api/datasets/{0}/charts")]
    [InlineData("/api/datasets/{0}/sql/schema")]
    public async Task EveryAnalyticalEndpoint_HandlesAnUnknownDataset(string template)
    {
        var response = await _client.GetAsync(string.Format(template, Guid.NewGuid()));

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await response.ReadEnvelopeAsync()).Success.ShouldBeFalse();
    }

    [Fact]
    public async Task MalformedJson_ReturnsABadRequestWithoutInternals()
    {
        using var content = new StringContent("{ not json", Encoding.UTF8, "application/json");

        var response = await _client.PostAsync($"/api/datasets/{Guid.NewGuid()}/chat", content);
        var body = await response.Content.ReadAsStringAsync();

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        body.ShouldNotContain("   at ");
        body.ShouldNotContain("Exception");
    }

    [Fact]
    public async Task ValidationFailures_ListEachFieldError()
    {
        var response = await _client.PostAsJsonAsync(
            $"/api/datasets/{Guid.NewGuid()}/chat",
            new ChatRequestDto { Question = new string('x', 5_000) });

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        var envelope = await response.ReadEnvelopeAsync();
        envelope.ErrorCode.ShouldBe("validation_failed");
        envelope.Errors.ShouldNotBeEmpty();
        envelope.ValidationErrors!["question"].ShouldNotBeEmpty();
    }

    [Fact]
    public async Task ErrorResponses_NeverContainStackTraces()
    {
        var responses = new[]
        {
            await _client.GetAsync($"/api/datasets/{Guid.NewGuid()}"),
            await _client.GetAsync($"/api/datasets/{Guid.NewGuid()}/preview?pageSize=-1"),
            await _client.UploadAsync(new byte[] { 0x4D, 0x5A, 0, 0, 0, 0, 0, 0, 0, 0 }, "x.csv")
        };

        foreach (var response in responses)
        {
            var body = await response.Content.ReadAsStringAsync();

            body.ShouldNotContain(" at AIDataAnalyst");
            body.ShouldNotContain("StackTrace");
            body.ShouldContain("\"success\":false");
        }
    }
}

public class QueryTimeoutTests : IDisposable
{
    private readonly ApiFactory _factory = new() { QueryTimeoutSeconds = 2 };
    private readonly HttpClient _client;

    public QueryTimeoutTests()
    {
        _client = _factory.CreateClient();
    }

    public void Dispose()
    {
        _client.Dispose();
        _factory.Dispose();
    }

    [Fact]
    public async Task ARunawayQuery_IsInterruptedAtTheTimeLimit()
    {
        // A triple self-join passes every syntactic rule — it is a read-only SELECT on the dataset
        // table — and would produce billions of rows. Only the execution time limit stops it.
        var rows = string.Join('\n', Enumerable.Range(1, 1500).Select(i => $"{i},{i * 2}"));
        var status = await _client.UploadAndWaitAsync(Encoding.UTF8.GetBytes("A,B\n" + rows), "wide.csv");

        var stopwatch = System.Diagnostics.Stopwatch.StartNew();

        var response = await _client.PostDataAsync<AIDataAnalyst.Application.Dtos.Sql.SqlQueryResponseDto>(
            $"/api/datasets/{status.Id}/sql/execute",
            new AIDataAnalyst.Application.Dtos.Sql.SqlExecuteRequestDto
            {
                Sql = "SELECT COUNT(*) FROM dataset x JOIN dataset y JOIN dataset z"
            });

        stopwatch.Stop();

        response.IsValid.ShouldBeFalse();
        response.ValidationError!.ShouldContain("time limit");
        stopwatch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(15));
    }
}

public class RateLimitingTests : IDisposable
{
    private readonly ApiFactory _factory = new() { RateLimitPerMinute = 3 };
    private readonly HttpClient _client;

    public RateLimitingTests()
    {
        _client = _factory.CreateClient();
    }

    public void Dispose()
    {
        _client.Dispose();
        _factory.Dispose();
    }

    [Fact]
    public async Task ExceedingTheLimit_ReturnsTooManyRequestsInTheStandardEnvelope()
    {
        HttpResponseMessage? last = null;

        for (var i = 0; i < 5; i++)
        {
            last = await _client.GetAsync("/api/dashboard");
        }

        last!.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);

        var envelope = await last.ReadEnvelopeAsync();
        envelope.ErrorCode.ShouldBe("rate_limited");
    }
}
