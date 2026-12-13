namespace AgentServices.Models;

public class ListResult
{
    public bool Found { get; }

    public ListResult(bool found) => Found = found;
}
