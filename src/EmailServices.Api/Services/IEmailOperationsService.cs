using EmailAgent.Entities;

namespace EmailServices.Api.Services;

public interface IEmailOperationsService
{
    Task<GetEmailResponse> GetEmailsAsync(string service, string userEmail, int count = 10);

    Task<EmailOperationResult> DeleteEmailAsync(string emailId, string service, string userEmail);

    Task<EmailOperationResult> MoveEmailAsync(string emailId, string service, string userEmail, string destinationFolder);

    Task<CreateFolderResponse> CreateFolderAsync(string service, string userEmail, string folderName);

    Task<SendEmailResult> SendEmailAsync(string service, string userEmail, SendEmailRequest request);
}
