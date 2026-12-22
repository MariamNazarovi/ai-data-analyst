using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using AIDataAnalyst.Application.Dtos.Common;
using AIDataAnalyst.Application.Dtos.Datasets;
using Shouldly;

namespace AIDataAnalyst.IntegrationTests.Infrastructure;

/// <summary>Request helpers shared by the integration tests.</summary>
public static class ApiClientExtensions
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static string SampleSalesPath =>
        Path.Combine(AppContext.BaseDirectory, "TestData", "sample-sales.csv");

    public static async Task<HttpResponseMessage> UploadAsync(
        this HttpClient client,
        byte[] content,
        string fileName,
        string contentType = "text/csv")
    {
        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(content);
        file.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        form.Add(file, "file", fileName);

        return await client.PostAsync("/api/datasets/upload", form);
    }

    /// <summary>Uploads a file and waits for background profiling to reach a terminal state.</summary>
    public static async Task<DatasetStatusDto> UploadAndWaitAsync(
        this HttpClient client,
        byte[] content,
        string fileName,
        string contentType = "text/csv")
    {
        var response = await client.UploadAsync(content, fileName, contentType);
        response.StatusCode.ShouldBe(System.Net.HttpStatusCode.Accepted, await response.Content.ReadAsStringAsync());

        var dataset = await response.ReadDataAsync<DatasetDetailDto>();

        return await client.WaitForProcessingAsync(dataset.Id);
    }

    /// <summary>
    /// Polls the status endpoint the way the frontend does. Profiling runs on the background worker,
    /// so there is no synchronous completion to wait on — which is exactly the behaviour under test.
    /// </summary>
    public static async Task<DatasetStatusDto> WaitForProcessingAsync(this HttpClient client, Guid datasetId)
    {
        var deadline = DateTime.UtcNow.AddSeconds(60);

        while (DateTime.UtcNow < deadline)
        {
            var status = await client.GetDataAsync<DatasetStatusDto>($"/api/datasets/{datasetId}/status");

            if (status.IsTerminal)
            {
                return status;
            }

            await Task.Delay(100);
        }

        throw new TimeoutException($"Dataset {datasetId} did not finish processing within 60 seconds.");
    }

    public static async Task<T> GetDataAsync<T>(this HttpClient client, string url)
    {
        var response = await client.GetAsync(url);
        response.IsSuccessStatusCode.ShouldBeTrue(await response.Content.ReadAsStringAsync());

        return await response.ReadDataAsync<T>();
    }

    public static async Task<T> PostDataAsync<T>(this HttpClient client, string url, object? body)
    {
        var response = await client.PostAsJsonAsync(url, body, Json);
        response.IsSuccessStatusCode.ShouldBeTrue(await response.Content.ReadAsStringAsync());

        return await response.ReadDataAsync<T>();
    }

    public static async Task<T> ReadDataAsync<T>(this HttpResponseMessage response)
    {
        var envelope = await response.Content.ReadFromJsonAsync<ApiResponse<T>>(Json);

        envelope.ShouldNotBeNull();
        envelope.Success.ShouldBeTrue(envelope.Message);

        return envelope.Data ?? throw new InvalidOperationException("The response envelope carried no data.");
    }

    public static async Task<ApiResponse> ReadEnvelopeAsync(this HttpResponseMessage response)
    {
        var envelope = await response.Content.ReadFromJsonAsync<ApiResponse>(Json);

        envelope.ShouldNotBeNull();

        return envelope;
    }
}
