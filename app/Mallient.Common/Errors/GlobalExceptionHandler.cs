using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace Mallient.Common.Errors;

/// <summary>
/// Last line of defence: logs any exception that escapes a request with full detail, and returns a
/// short, generic problem response to the caller. Exception details are never included in the response.
/// </summary>
public sealed class GlobalExceptionHandler : IExceptionHandler
{
    /// <summary>Non-standard status (nginx convention) recorded when the client went away mid-request.</summary>
    private const int ClientClosedRequest = 499;

    private readonly IProblemDetailsService _problemDetails;
    private readonly ILogger<GlobalExceptionHandler> _logger;

    public GlobalExceptionHandler(IProblemDetailsService problemDetails, ILogger<GlobalExceptionHandler> logger)
    {
        _problemDetails = problemDetails;
        _logger = logger;
    }

    public async ValueTask<bool> TryHandleAsync(HttpContext http, Exception exception, CancellationToken cancellationToken)
    {
        var method = http.Request.Method;
        var path = http.Request.Path.Value;

        if (exception is OperationCanceledException && http.RequestAborted.IsCancellationRequested)
        {
            _logger.LogInformation("Request cancelled by the client: {Method} {Path}", method, path);
            http.Response.StatusCode = ClientClosedRequest;
            return true;
        }

        var (status, errorCode) = exception switch
        {
            BadHttpRequestException bad => (bad.StatusCode, ErrorCodes.FromStatus(bad.StatusCode)),
            UpstreamConfigurationException => (StatusCodes.Status503ServiceUnavailable, ErrorCodes.ServiceUnavailable),
            _ => (StatusCodes.Status500InternalServerError, ErrorCodes.InternalError),
        };

        if (status >= 500)
            _logger.LogError(exception, "Unhandled exception for {Method} {Path} (traceId {TraceId})", method, path, http.TraceIdentifier);
        else
            _logger.LogWarning(exception, "Rejected malformed request {Method} {Path}", method, path);

        if (http.Response.HasStarted)
            return false; // too late to change the response; let the server abort it.

        http.Response.StatusCode = status;

        // Exception details are logged above, never returned to the caller.
        var problem = new ProblemDetails
        {
            Status = status,
            Detail = ErrorCodes.Message(errorCode),
        };
        problem.Extensions["errorCode"] = errorCode;

        return await _problemDetails.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = http,
            ProblemDetails = problem,
            Exception = exception,
        });
    }
}
