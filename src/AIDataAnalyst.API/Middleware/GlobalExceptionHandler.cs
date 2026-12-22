using System.Text.Json;
using AIDataAnalyst.Application.Dtos.Common;
using AIDataAnalyst.Domain.Exceptions;
using Microsoft.AspNetCore.Diagnostics;

namespace AIDataAnalyst.API.Middleware;

/// <summary>
/// Turns every unhandled exception into the same response envelope.
/// </summary>
/// <remarks>
/// <para>
/// The rule that shapes this class: exceptions the application raises deliberately carry messages
/// written for users, and those are returned. Everything else is a fault, and the client is told
/// only that something went wrong — with a trace id that ties their report to the log entry holding
/// the stack trace.
/// </para>
/// <para>
/// That distinction is the entire reason <see cref="DomainException"/> exists. Returning
/// <c>ex.Message</c> for arbitrary exceptions is how connection strings, file paths and SQL
/// fragments end up in a browser.
/// </para>
/// </remarks>
public sealed class GlobalExceptionHandler : IExceptionHandler
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly ILogger<GlobalExceptionHandler> _logger;

    public GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger)
    {
        _logger = logger;
    }

    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        // A cancelled request has no client left to answer, and logging it as an error would fill
        // the log with noise every time someone navigates away mid-request.
        if (exception is OperationCanceledException && httpContext.RequestAborted.IsCancellationRequested)
        {
            _logger.LogInformation("Request {Path} was cancelled by the client.", httpContext.Request.Path);

            return true;
        }

        var traceId = httpContext.TraceIdentifier;
        var response = BuildResponse(exception, traceId, httpContext);

        httpContext.Response.StatusCode = exception is DomainException domain ? domain.StatusCode : 500;
        httpContext.Response.ContentType = "application/json";

        await httpContext.Response.WriteAsJsonAsync(response, SerializerOptions, cancellationToken);

        return true;
    }

    private ApiResponse BuildResponse(Exception exception, string traceId, HttpContext httpContext)
    {
        switch (exception)
        {
            case Domain.Exceptions.ValidationException validation:
                _logger.LogInformation(
                    "Validation failed for {Path}: {Message}",
                    httpContext.Request.Path,
                    validation.Message);

                return new ApiResponse
                {
                    Success = false,
                    Message = validation.Message,
                    ErrorCode = validation.ErrorCode,
                    Errors = validation.Errors.SelectMany(e => e.Value).ToArray(),
                    ValidationErrors = validation.Errors.ToDictionary(e => e.Key, e => e.Value),
                    TraceId = traceId
                };

            case DomainException domain:
                // Expected failures are logged at information: they are the application working
                // correctly, not something to page anyone about.
                _logger.LogInformation(
                    "{ErrorCode} on {Path}: {Message}",
                    domain.ErrorCode,
                    httpContext.Request.Path,
                    domain.Message);

                return new ApiResponse
                {
                    Success = false,
                    Message = domain.Message,
                    ErrorCode = domain.ErrorCode,
                    TraceId = traceId
                };

            case BadHttpRequestException badRequest:
                _logger.LogInformation(
                    "Malformed request on {Path}: {Message}",
                    httpContext.Request.Path,
                    badRequest.Message);

                return new ApiResponse
                {
                    Success = false,
                    Message = "The request could not be read. Check the request body and content type.",
                    ErrorCode = "bad_request",
                    TraceId = traceId
                };

            default:
                _logger.LogError(
                    exception,
                    "Unhandled exception on {Method} {Path} (trace {TraceId}).",
                    httpContext.Request.Method,
                    httpContext.Request.Path,
                    traceId);

                return new ApiResponse
                {
                    Success = false,
                    Message =
                        "An unexpected error occurred. If it persists, quote the trace id when reporting it.",
                    ErrorCode = "internal_error",
                    TraceId = traceId
                };
        }
    }
}
