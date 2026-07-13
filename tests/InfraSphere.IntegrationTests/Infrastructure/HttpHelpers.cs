using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace InfraSphere.IntegrationTests.Infrastructure;

/// <summary>The error document, as a client sees it. Mirrors <c>docs/api-standards.md</c>.</summary>
public sealed record ProblemBody
{
    public int Status { get; init; }

    public string? Title { get; init; }

    public string? Detail { get; init; }

    public string? Instance { get; init; }

    public string? Code { get; init; }

    public string? TraceId { get; init; }

    public Dictionary<string, string[]>? Errors { get; init; }
}

public static class HttpHelpers
{
    public const string ProblemContentType = "application/problem+json";
    public const string CorrelationHeader = "X-Correlation-ID";

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    public static async Task<T> ReadAsync<T>(this HttpResponseMessage response)
    {
        var value = await response.Content.ReadFromJsonAsync<T>(Json);
        return value ?? throw new InvalidOperationException("The response body was empty.");
    }

    /// <summary>
    /// Reads the error document, asserting on the way that the response is one: the right
    /// status, the right content type, and the fields every failure must carry.
    /// </summary>
    public static async Task<ProblemBody> ShouldBeProblemAsync(this HttpResponseMessage response, HttpStatusCode status, string code)
    {
        var raw = await response.Content.ReadAsStringAsync();

        response.StatusCode.Should().Be(status, $"the body was: {raw}");
        response.Content.Headers.ContentType?.MediaType.Should().Be(ProblemContentType);

        var problem = JsonSerializer.Deserialize<ProblemBody>(raw, Json)
            ?? throw new InvalidOperationException("The error body was empty.");

        problem.Status.Should().Be((int)status);
        problem.Code.Should().Be(code, $"the body was: {raw}");
        problem.Title.Should().NotBeNullOrWhiteSpace();
        problem.Instance.Should().Be(response.RequestMessage!.RequestUri!.AbsolutePath);

        // The trace id in the body and the header are one value, so either can be quoted.
        problem.TraceId.Should().NotBeNullOrWhiteSpace();
        response.Headers.GetValues(CorrelationHeader).Should().ContainSingle().Which.Should().Be(problem.TraceId);

        return problem;
    }

    public static Task<HttpResponseMessage> PutJsonAsync<T>(this HttpClient client, string url, T body) =>
        client.PutAsJsonAsync(url, body, Json);

    public static Task<HttpResponseMessage> PostJsonAsync<T>(this HttpClient client, string url, T body) =>
        client.PostAsJsonAsync(url, body, Json);

    public static StringContent RawJson(string json) => new(json, System.Text.Encoding.UTF8, "application/json");
}
