using Amazon.Lambda.AspNetCoreServer;
using Amazon.Lambda.Core;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Infrastructure;

namespace Mallient.Common.Errors;

/// <summary>
/// Builds the single error shape the API returns (RFC 9457 problem details):
/// <code>
/// {
///   "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
///   "title": "Unauthorized",
///   "status": 401,
///   "detail": "Authentication is required.",
///   "instance": "/api/v1/accounts",
///   "errorCode": "unauthorized",
///   "traceId": "00-...",
///   "requestId": "aws-lambda-request-id"
/// }
/// </code>
/// </summary>
public static class ApiProblem
{
    public const string ContentType = "application/problem+json";

    /// <summary>
    /// Fills in the fields every error response carries. Registered as
    /// <see cref="ProblemDetailsOptions.CustomizeProblemDetails"/>, so it also applies to framework-generated
    /// problems (404s, model validation, unhandled exceptions).
    /// </summary>
    public static void Customize(ProblemDetailsContext context)
    {
        var http = context.HttpContext;
        var problem = context.ProblemDetails;

        problem.Instance ??= http.Request.Path;
        problem.Extensions.TryAdd("errorCode", ErrorCodes.FromStatus(problem.Status ?? http.Response.StatusCode));
        problem.Detail ??= ErrorCodes.Message(problem.Extensions["errorCode"] as string ?? "");
        problem.Extensions.TryAdd("traceId", System.Diagnostics.Activity.Current?.Id ?? http.TraceIdentifier);

        if (http.Items.TryGetValue(AbstractAspNetCoreFunction.LAMBDA_CONTEXT, out var lambda) && lambda is ILambdaContext lambdaContext)
            problem.Extensions.TryAdd("requestId", lambdaContext.AwsRequestId);
    }

    /// <summary>
    /// Creates an error result for returning from an action or filter. The <c>detail</c> is the short generic
    /// message for <paramref name="errorCode"/> unless <paramref name="detail"/> is given. Only pass a detail that is
    /// safe to show callers (e.g. the brokerage's own error message), never exception text.
    /// </summary>
    public static ObjectResult Result(
        HttpContext http, int status, string errorCode, IReadOnlyDictionary<string, object?>? extensions = null, string? detail = null)
    {
        detail = string.IsNullOrWhiteSpace(detail) ? ErrorCodes.Message(errorCode) : detail;
        var factory = http.RequestServices?.GetService<ProblemDetailsFactory>();
        var problem = factory?.CreateProblemDetails(http, status, detail: detail)
                      ?? new ProblemDetails { Status = status, Detail = detail, Instance = http.Request.Path };

        problem.Detail = detail;
        problem.Extensions["errorCode"] = errorCode;
        if (extensions != null)
        {
            foreach (var (key, value) in extensions)
            {
                if (value != null)
                    problem.Extensions[key] = value;
            }
        }

        var result = new ObjectResult(problem) { StatusCode = status };
        result.ContentTypes.Add(ContentType);
        return result;
    }
}
