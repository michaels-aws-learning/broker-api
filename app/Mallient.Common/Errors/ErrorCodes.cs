namespace Mallient.Common.Errors;

/// <summary>
/// Stable, machine-readable error codes returned in the <c>errorCode</c> field of every error response.
/// Clients should branch on these rather than on <c>title</c>/<c>detail</c>, which are human-readable and may change.
/// </summary>
public static class ErrorCodes
{
    public const string BadRequest = "bad_request";
    public const string Unauthorized = "unauthorized";
    public const string InvalidToken = "invalid_token";
    public const string Forbidden = "forbidden";
    public const string NotFound = "not_found";
    public const string MethodNotAllowed = "method_not_allowed";
    public const string Conflict = "conflict";
    public const string UnsupportedMediaType = "unsupported_media_type";
    public const string ValidationFailed = "validation_failed";
    public const string RateLimited = "rate_limited";
    public const string RequestFailed = "request_failed";

    public const string InternalError = "internal_error";
    public const string UpstreamError = "upstream_error";
    public const string UpstreamUnavailable = "upstream_unavailable";
    public const string UpstreamTimeout = "upstream_timeout";
    public const string ServiceUnavailable = "service_unavailable";
    public const string AuthServiceUnavailable = "auth_service_unavailable";

    /// <summary>409: the caller's profile is already linked to a brokerage account.</summary>
    public const string AccountAlreadyExists = "account_already_exists";
    /// <summary>502: the brokerage account was created but could not be saved to the caller's profile.</summary>
    public const string AccountLinkFailed = "account_link_failed";

    /// <summary>
    /// The short, client-safe message returned in <c>detail</c> for each code. Responses never include
    /// exception text or upstream messages; those go to the logs only.
    /// </summary>
    public static string Message(string errorCode) => errorCode switch
    {
        BadRequest => "The request is invalid.",
        Unauthorized => "Authentication is required.",
        InvalidToken => "The access token is invalid or expired.",
        Forbidden => "You do not have permission to perform this action.",
        NotFound => "The requested resource was not found.",
        MethodNotAllowed => "This method is not allowed for the requested resource.",
        Conflict => "The request conflicts with the current state of the resource.",
        UnsupportedMediaType => "The request content type is not supported.",
        ValidationFailed => "The request could not be processed. Please check the submitted values.",
        RateLimited => "Too many requests. Please try again later.",
        UpstreamError => "The brokerage service could not complete the request.",
        UpstreamUnavailable => "The brokerage service is currently unavailable.",
        UpstreamTimeout => "The brokerage service did not respond in time.",
        ServiceUnavailable => "The service is temporarily unavailable.",
        AuthServiceUnavailable => "Authentication is temporarily unavailable.",
        AccountAlreadyExists => "A brokerage account already exists for this user.",
        AccountLinkFailed => "The brokerage account was created but could not be linked to your profile. Please contact support; do not retry.",
        InternalError => "An unexpected error occurred.",
        _ => "The request could not be completed.",
    };

    /// <summary>Default code for a status when nothing more specific applies.</summary>
    public static string FromStatus(int status) => status switch
    {
        400 => BadRequest,
        401 => Unauthorized,
        403 => Forbidden,
        404 => NotFound,
        405 => MethodNotAllowed,
        409 => Conflict,
        415 => UnsupportedMediaType,
        422 => ValidationFailed,
        429 => RateLimited,
        502 => UpstreamError,
        503 => ServiceUnavailable,
        504 => UpstreamTimeout,
        >= 500 => InternalError,
        _ => RequestFailed,
    };
}
