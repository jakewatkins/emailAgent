using AgentServices.Services;

namespace AgentServices.Tests;

public class ListServiceNameTests
{
    [Theory]
    [InlineData("bills", "bills")]
    [InlineData("Bills", "bills")]
    [InlineData("  bills  ", "bills")]
    [InlineData("spam-email_2", "spam-email_2")]
    public void ValidName_IsTrimmedAndLowercased(string raw, string expected)
    {
        Assert.True(ListService.TryNormalizeName(raw, out var name));
        Assert.Equal(expected, name);
    }

    [Theory]
    [InlineData("../x")]
    [InlineData("a/b")]
    [InlineData("a.b")]
    [InlineData("a\\b")]
    [InlineData("a b")]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void InvalidName_IsRejected(string? raw)
    {
        Assert.False(ListService.TryNormalizeName(raw, out _));
    }
}
