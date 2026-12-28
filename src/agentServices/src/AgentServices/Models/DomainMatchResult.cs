namespace AgentServices.Models;

public record DomainMatch(string Domain, string Classification);

public record DomainMatchResult(string? Message, IReadOnlyList<DomainMatch> Matches);
