namespace AgentServices.Models;

public class ClassifyResult
{
    public string Category { get; }
    public bool Found { get; }

    public ClassifyResult(string category = "", bool found = false)
    {
        Category = category;
        Found = found;
    }
}
