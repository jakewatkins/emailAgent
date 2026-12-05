using EmailAgent.Entities;
using Google;
using Google.Apis.Auth.OAuth2.Responses;
using Microsoft.Graph.Models.ODataErrors;
using Microsoft.Identity.Client;

namespace EmailAgent.Core;

/// <summary>
/// Translates provider and infrastructure exceptions into <see cref="EmailOperationResult"/> failures
/// using the fixed <see cref="EmailOperationErrorCodes"/>.
/// </summary>
public static class EmailOperationErrorMapper
{
    private static readonly string[] GmailRateLimitReasons = { "rateLimitExceeded", "userRateLimitExceeded" };

    /// <param name="ex">The exception thrown by the provider call.</param>
    /// <param name="context">What failed, e.g. "Gmail could not delete email {id}". Prefixed to the message.</param>
    public static EmailOperationResult FromException(Exception ex, string context)
    {
        // Services sometimes wrap the real cause (e.g. GmailService auth failures), so use the
        // first exception in the chain that we recognize.
        for (var current = ex; current != null; current = current.InnerException)
        {
            var mapped = TryMap(current);
            if (mapped != null)
                return EmailOperationResult.Fail(mapped.Value.Code, $"{context}: {mapped.Value.Message}");
        }

        return EmailOperationResult.Fail(EmailOperationErrorCodes.InternalError, $"{context}: {ex.Message}");
    }

    private static (int Code, string Message)? TryMap(Exception ex) => ex switch
    {
        GoogleApiException g => (MapGoogle(g), g.Error?.Message ?? g.Message),
        ODataError o => (MapStatus(o.ResponseStatusCode), o.Error?.Message ?? o.Message),
        TokenResponseException t => (EmailOperationErrorCodes.AuthenticationFailed,
            t.Error?.ErrorDescription ?? t.Error?.Error ?? t.Message),
        MsalException m => (EmailOperationErrorCodes.AuthenticationFailed, m.Message),
        HttpRequestException h => (EmailOperationErrorCodes.ProviderError, h.Message),
        TaskCanceledException or TimeoutException => (EmailOperationErrorCodes.ProviderError, ex.Message),
        _ => null
    };

    private static int MapGoogle(GoogleApiException ex)
    {
        var status = (int)ex.HttpStatusCode;
        if (status == 403 && ex.Error?.Errors?.Any(e => GmailRateLimitReasons.Contains(e.Reason)) == true)
            return EmailOperationErrorCodes.RateLimited;

        return MapStatus(status);
    }

    private static int MapStatus(int status) => status switch
    {
        401 => EmailOperationErrorCodes.AuthenticationFailed,
        403 => EmailOperationErrorCodes.PermissionDenied,
        404 => EmailOperationErrorCodes.NotFound,
        409 => EmailOperationErrorCodes.Conflict,
        429 => EmailOperationErrorCodes.RateLimited,
        >= 500 => EmailOperationErrorCodes.ProviderError,
        >= 400 => EmailOperationErrorCodes.InvalidRequest,
        _ => EmailOperationErrorCodes.InternalError
    };
}
