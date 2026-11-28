using System.Net;
using EmailAgent.Core;
using EmailAgent.Entities;
using Google;
using Google.Apis.Auth.OAuth2.Responses;
using Google.Apis.Requests;
using Microsoft.Graph.Models.ODataErrors;
using Microsoft.Identity.Client;

namespace emailServices.Tests.Unit
{
    // Offline: no network, no settings.json.
    public class EmailOperationErrorMapperTests
    {
        private const string Context = "Gmail could not delete email abc";

        private static GoogleApiException Google(HttpStatusCode status, string message, string? reason = null)
        {
            var ex = new GoogleApiException("gmail", message) { HttpStatusCode = status };
            ex.Error = new RequestError
            {
                Code = (int)status,
                Message = message,
                Errors = reason == null ? new List<SingleError>() : new List<SingleError> { new() { Reason = reason, Message = message } }
            };
            return ex;
        }

        private static ODataError Graph(int status, string code, string message) =>
            new() { ResponseStatusCode = status, Error = new MainError { Code = code, Message = message } };

        [Theory]
        [InlineData(HttpStatusCode.BadRequest, EmailOperationErrorCodes.InvalidRequest)]
        [InlineData(HttpStatusCode.Unauthorized, EmailOperationErrorCodes.AuthenticationFailed)]
        [InlineData(HttpStatusCode.Forbidden, EmailOperationErrorCodes.PermissionDenied)]
        [InlineData(HttpStatusCode.NotFound, EmailOperationErrorCodes.NotFound)]
        [InlineData(HttpStatusCode.Conflict, EmailOperationErrorCodes.Conflict)]
        [InlineData(HttpStatusCode.Gone, EmailOperationErrorCodes.InvalidRequest)]
        [InlineData(HttpStatusCode.TooManyRequests, EmailOperationErrorCodes.RateLimited)]
        [InlineData(HttpStatusCode.InternalServerError, EmailOperationErrorCodes.ProviderError)]
        [InlineData(HttpStatusCode.ServiceUnavailable, EmailOperationErrorCodes.ProviderError)]
        public void GoogleApiException_MapsByStatus(HttpStatusCode status, int expected)
        {
            var result = EmailOperationErrorMapper.FromException(Google(status, "provider says no"), Context);

            Assert.False(result.Success);
            Assert.Equal(expected, result.ErrorCode);
        }

        [Theory]
        [InlineData("rateLimitExceeded")]
        [InlineData("userRateLimitExceeded")]
        public void GoogleApiException_403WithRateLimitReason_IsRateLimited(string reason)
        {
            var result = EmailOperationErrorMapper.FromException(Google(HttpStatusCode.Forbidden, "slow down", reason), Context);

            Assert.Equal(EmailOperationErrorCodes.RateLimited, result.ErrorCode);
        }

        [Fact]
        public void GoogleApiException_403WithOtherReason_IsPermissionDenied()
        {
            var result = EmailOperationErrorMapper.FromException(Google(HttpStatusCode.Forbidden, "nope", "insufficientPermissions"), Context);

            Assert.Equal(EmailOperationErrorCodes.PermissionDenied, result.ErrorCode);
        }

        [Theory]
        [InlineData(400, EmailOperationErrorCodes.InvalidRequest)]
        [InlineData(401, EmailOperationErrorCodes.AuthenticationFailed)]
        [InlineData(403, EmailOperationErrorCodes.PermissionDenied)]
        [InlineData(404, EmailOperationErrorCodes.NotFound)]
        [InlineData(409, EmailOperationErrorCodes.Conflict)]
        [InlineData(429, EmailOperationErrorCodes.RateLimited)]
        [InlineData(500, EmailOperationErrorCodes.ProviderError)]
        [InlineData(503, EmailOperationErrorCodes.ProviderError)]
        public void ODataError_MapsByStatus(int status, int expected)
        {
            var result = EmailOperationErrorMapper.FromException(Graph(status, "SomeCode", "graph says no"), Context);

            Assert.Equal(expected, result.ErrorCode);
        }

        [Fact]
        public void TokenResponseException_IsAuthenticationFailed()
        {
            var ex = new TokenResponseException(new TokenErrorResponse { Error = "invalid_grant", ErrorDescription = "Token has been expired or revoked." });

            var result = EmailOperationErrorMapper.FromException(ex, Context);

            Assert.Equal(EmailOperationErrorCodes.AuthenticationFailed, result.ErrorCode);
        }

        [Fact]
        public void MsalUiRequiredException_IsAuthenticationFailed()
        {
            var ex = new MsalUiRequiredException("invalid_grant", "AADSTS70000: refresh token expired");

            var result = EmailOperationErrorMapper.FromException(ex, Context);

            Assert.Equal(EmailOperationErrorCodes.AuthenticationFailed, result.ErrorCode);
        }

        [Fact]
        public void HttpRequestException_IsProviderError()
        {
            var result = EmailOperationErrorMapper.FromException(new HttpRequestException("connection reset"), Context);

            Assert.Equal(EmailOperationErrorCodes.ProviderError, result.ErrorCode);
        }

        [Fact]
        public void Timeout_IsProviderError()
        {
            Assert.Equal(EmailOperationErrorCodes.ProviderError,
                EmailOperationErrorMapper.FromException(new TaskCanceledException("timed out"), Context).ErrorCode);
            Assert.Equal(EmailOperationErrorCodes.ProviderError,
                EmailOperationErrorMapper.FromException(new TimeoutException("timed out"), Context).ErrorCode);
        }

        [Fact]
        public void UnrecognizedException_IsInternalError()
        {
            var result = EmailOperationErrorMapper.FromException(new InvalidOperationException("Key Vault unavailable"), Context);

            Assert.Equal(EmailOperationErrorCodes.InternalError, result.ErrorCode);
        }

        [Fact]
        public void WrappedKnownException_IsMappedByInnerException()
        {
            // GmailService wraps auth failures: InvalidOperationException("Failed to authenticate...", inner)
            var inner = new TokenResponseException(new TokenErrorResponse { Error = "invalid_grant" });
            var wrapped = new InvalidOperationException("Failed to authenticate with Gmail service", inner);

            var result = EmailOperationErrorMapper.FromException(wrapped, Context);

            Assert.Equal(EmailOperationErrorCodes.AuthenticationFailed, result.ErrorCode);
        }

        [Fact]
        public void Message_IncludesContextAndProviderMessage()
        {
            var result = EmailOperationErrorMapper.FromException(Graph(404, "ErrorItemNotFound", "The specified object was not found in the store."), Context);

            Assert.StartsWith(Context, result.ErrorMessage);
            Assert.Contains("The specified object was not found in the store.", result.ErrorMessage);
        }

        [Fact]
        public void Message_ForGoogleApiException_UsesProviderErrorMessage()
        {
            var result = EmailOperationErrorMapper.FromException(Google(HttpStatusCode.NotFound, "Requested entity was not found."), Context);

            Assert.Equal($"{Context}: Requested entity was not found.", result.ErrorMessage);
        }
    }

    public class EmailOperationResultTests
    {
        [Fact]
        public void Ok_IsSuccessWithNoError()
        {
            var result = EmailOperationResult.Ok();

            Assert.True(result.Success);
            Assert.Equal(EmailOperationErrorCodes.None, result.ErrorCode);
            Assert.Equal(string.Empty, result.ErrorMessage);
        }

        [Fact]
        public void Fail_CarriesCodeAndMessage()
        {
            var result = EmailOperationResult.Fail(EmailOperationErrorCodes.NotFound, "gone");

            Assert.False(result.Success);
            Assert.Equal(404, result.ErrorCode);
            Assert.Equal("gone", result.ErrorMessage);
        }

        [Fact]
        public void ErrorCodes_MatchHttpStatusValues()
        {
            Assert.Equal(0, EmailOperationErrorCodes.None);
            Assert.Equal(400, EmailOperationErrorCodes.InvalidRequest);
            Assert.Equal(401, EmailOperationErrorCodes.AuthenticationFailed);
            Assert.Equal(403, EmailOperationErrorCodes.PermissionDenied);
            Assert.Equal(404, EmailOperationErrorCodes.NotFound);
            Assert.Equal(409, EmailOperationErrorCodes.Conflict);
            Assert.Equal(429, EmailOperationErrorCodes.RateLimited);
            Assert.Equal(500, EmailOperationErrorCodes.InternalError);
            Assert.Equal(502, EmailOperationErrorCodes.ProviderError);
        }
    }
}
