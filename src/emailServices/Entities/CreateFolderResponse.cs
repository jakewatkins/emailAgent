namespace EmailAgent.Entities;

public class CreateFolderResponse
{
    public bool Success { get; set; }
    public string Message { get; set; } = string.Empty;
    public string FolderName { get; set; } = string.Empty;
    public string? ServiceSpecificId { get; set; }
    public EmailService Service { get; set; }

    /// <summary>0 on success; otherwise one of <see cref="EmailOperationErrorCodes"/>. Message holds the reason.</summary>
    public int ErrorCode { get; set; }
}
