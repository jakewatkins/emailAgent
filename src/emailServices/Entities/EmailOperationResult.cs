namespace EmailAgent.Entities;

/// <summary>
/// Outcome of an email operation (delete, move). On failure, <see cref="ErrorCode"/> is one of
/// <see cref="EmailOperationErrorCodes"/> and <see cref="ErrorMessage"/> says what went wrong.
/// </summary>
public class EmailOperationResult
{
    public bool Success { get; set; }
    public string ErrorMessage { get; set; } = string.Empty;
    public int ErrorCode { get; set; }

    public static EmailOperationResult Ok() => new() { Success = true };

    public static EmailOperationResult Fail(int errorCode, string errorMessage) =>
        new() { Success = false, ErrorCode = errorCode, ErrorMessage = errorMessage };
}
