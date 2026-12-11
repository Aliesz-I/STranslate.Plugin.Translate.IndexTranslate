using System.Text;

namespace STranslate.Plugin.Translate.IndexTranslate.Tests;

public class ThinkTagFilterTests
{
    [Fact]
    public void Process_PassesPlainTextThrough()
    {
        var filter = new ThinkTagFilter();
        var output = filter.Process("Hello ") + filter.Process("world") + filter.Flush();
        Assert.Equal("Hello world", output);
    }

    [Fact]
    public void Process_StripsSplitThinkTagsAcrossChunks()
    {
        var filter = new ThinkTagFilter();
        var chunks = new[] { "<thi", "nk>internal", " reasoning</th", "ink>\n\n你好，世界" };
        var sb = new StringBuilder();
        foreach (var chunk in chunks)
            sb.Append(filter.Process(chunk));
        sb.Append(filter.Flush());

        Assert.Equal("你好，世界", sb.ToString());
    }

    [Fact]
    public void Process_HandlesStrayLeadingCloseTag()
    {
        var filter = new ThinkTagFilter();
        var output = filter.Process("hidden thought</think>\n译文结果") + filter.Flush();
        Assert.Equal("译文结果", output);
    }

    [Fact]
    public void Process_PreservesAngleBracketsThatAreNotThinkTags()
    {
        var filter = new ThinkTagFilter();
        var output = filter.Process("a < b and <div>ok</div>") + filter.Flush();
        Assert.Equal("a < b and <div>ok</div>", output);
    }

    [Fact]
    public void Process_PreservesLiteralThinkTagsInsideBodyText()
    {
        var filter = new ThinkTagFilter(allowStrayCloseTag: false);
        var chunks = new[] { "请在文档中保留 ", "<think>", " 和 ", "</think>", " 标签示例" };
        var sb = new StringBuilder();
        foreach (var chunk in chunks)
            sb.Append(filter.Process(chunk));
        sb.Append(filter.Flush());

        Assert.Equal("请在文档中保留 <think> 和 </think> 标签示例", sb.ToString());
        Assert.False(filter.IsInThink);
    }

    [Fact]
    public void Process_PreservesLiteralThinkTagsInFirstChunkWhenNotLeading()
    {
        var filter = new ThinkTagFilter(allowStrayCloseTag: false);
        var output = filter.Process("Keep <think>unclosed tag and </think> intact") + filter.Flush();
        Assert.Equal("Keep <think>unclosed tag and </think> intact", output);
        Assert.False(filter.IsInThink);
    }

    [Fact]
    public void Process_PreservesPartialCloseTagPendingWhenVisibleTextEmitted()
    {
        var filter = new ThinkTagFilter(allowStrayCloseTag: true);
        var output = filter.Process("a</th") + filter.Process("ink>正文") + filter.Flush();
        Assert.Equal("a</think>正文", output);
    }

    [Fact]
    public void Process_ReportsUnclosedLeadingThinkBlock()
    {
        var filter = new ThinkTagFilter(allowStrayCloseTag: true);
        var output = filter.Process("<think>still reasoning without end") + filter.Flush();
        Assert.Equal(string.Empty, output);
        Assert.True(filter.IsInThink);
    }
}
