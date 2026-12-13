using AgentServices.Services;

namespace AgentServices.Tests;

public class ListServiceSanitizeTests
{
    [Fact]
    public void ValidName_PassesThroughUnchanged()
    {
        Assert.Equal("spam-email-blacklist", ListService.SanitizeListName("spam-email-blacklist"));
    }

    [Fact]
    public void Dots_AreStripped()
    {
        Assert.Equal("mylist", ListService.SanitizeListName("my.list"));
    }

    [Fact]
    public void ForwardSlashes_AreStripped()
    {
        Assert.Equal("foobar", ListService.SanitizeListName("foo/bar"));
    }

    [Fact]
    public void Backslashes_AreStripped()
    {
        Assert.Equal("foobar", ListService.SanitizeListName("foo\\bar"));
    }

    [Fact]
    public void AllInvalidChars_ReturnsEmptyString()
    {
        Assert.Equal(string.Empty, ListService.SanitizeListName(".../"));
    }
}
