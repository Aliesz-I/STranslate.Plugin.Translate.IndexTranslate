namespace STranslate.Plugin.Translate.IndexTranslate.Tests;

public class IndexTranslateUrlTests
{
    [Theory]
    [InlineData(null, "https://index-translate.bilibili.com/v1/chat/completions")]
    [InlineData("", "https://index-translate.bilibili.com/v1/chat/completions")]
    [InlineData("   ", "https://index-translate.bilibili.com/v1/chat/completions")]
    [InlineData("https://index-translate.bilibili.com/v1", "https://index-translate.bilibili.com/v1/chat/completions")]
    [InlineData("https://index-translate.bilibili.com/v1/", "https://index-translate.bilibili.com/v1/chat/completions")]
    [InlineData("http://127.0.0.1:8000", "http://127.0.0.1:8000/v1/chat/completions")]
    [InlineData("http://127.0.0.1:8000/", "http://127.0.0.1:8000/v1/chat/completions")]
    [InlineData("http://127.0.0.1:8000/v1/chat/completions", "http://127.0.0.1:8000/v1/chat/completions")]
    [InlineData("https://example.com/api/chat#", "https://example.com/api/chat")]
    [InlineData("#", "https://index-translate.bilibili.com/v1/chat/completions")]
    public void BuildChatUrl_ResolvesExpectedEndpoint(string? input, string expected)
    {
        var actual = IndexTranslateUrl.BuildChatUrl(input);
        Assert.Equal(expected, actual);
    }

    [Theory]
    [InlineData(null, "https://index-translate.bilibili.com/v1/models")]
    [InlineData("https://index-translate.bilibili.com/v1", "https://index-translate.bilibili.com/v1/models")]
    [InlineData("http://127.0.0.1:8000", "http://127.0.0.1:8000/v1/models")]
    [InlineData("https://example.com/custom/v2/chat/completions", "https://example.com/custom/v2/models")]
    [InlineData("https://example.com/custom/endpoint#", "https://example.com/v1/models")]
    public void BuildModelsUrl_ResolvesExpectedEndpoint(string? input, string expected)
    {
        var actual = IndexTranslateUrl.BuildModelsUrl(input);
        Assert.Equal(expected, actual);
    }
}
