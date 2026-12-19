namespace AgentServices.Models;

public record MessageResult(string? Message);

public record ClassificationsResult(string? Message, IReadOnlyList<string> Classifications);

public record EmailsResult(string? Message, IReadOnlyList<string> Emails);
