using AIDataAnalyst.Application.Common;

namespace AIDataAnalyst.Application.Abstractions.Ai;

/// <summary>
/// Turns a model's text response into a typed object, or reports why it could not.
/// </summary>
/// <remarks>
/// Free-form text is never used where structure is required. Models are asked for JSON and then
/// held to it here: fenced code blocks are unwrapped, leading prose is discarded, and the result
/// must deserialise into the expected type. A malformed response is a normal outcome that the
/// caller handles by falling back, not an exception that fails the user's request.
/// </remarks>
public interface IStructuredResponseParser
{
    Result<T> Parse<T>(string? rawContent) where T : class;

    /// <summary>
    /// Extracts the first complete JSON object or array from a response, unwrapping code fences.
    /// Returns <c>null</c> when there is nothing that looks like JSON.
    /// </summary>
    string? ExtractJson(string? rawContent);
}
