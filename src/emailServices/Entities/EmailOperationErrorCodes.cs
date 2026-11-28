namespace EmailAgent.Entities;

/// <summary>
/// Fixed error codes for <see cref="EmailOperationResult"/>. Values deliberately match HTTP status codes
/// so the API can return them as the response status and clients can apply standard retry rules.
/// Provider-specific details are logged, not returned.
/// </summary>
public static class EmailOperationErrorCodes
{
    public const int None = 0;
    public const int InvalidRequest = 400;
    public const int AuthenticationFailed = 401;
    public const int PermissionDenied = 403;
    public const int NotFound = 404;
    public const int Conflict = 409;
    public const int RateLimited = 429;
    public const int InternalError = 500;
    public const int ProviderError = 502;
}
