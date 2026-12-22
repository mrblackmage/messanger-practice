using Messenger.Core.Models;
using Xunit;

namespace Messenger.Tests;

public class ApacheLogParserTests
{
    [Fact]
    public void ParsesValidApacheCombinedLogLine()
    {
        const string line = "127.0.0.1 - frank [10/Oct/2000:13:55:36 -0700] \"GET /apache_pb.gif HTTP/1.0\" 200 2326 \"http://example.com/start.html\" \"Mozilla/5.0\"";

        var parsed = ApacheLogParser.TryParse(line, out var entry);

        Assert.True(parsed);
        Assert.NotNull(entry);
        Assert.Equal("127.0.0.1", entry.IpAddress);
        Assert.Equal("GET", entry.Method);
        Assert.Equal("/apache_pb.gif", entry.Url);
        Assert.Equal(200, entry.StatusCode);
        Assert.Equal(2326, entry.Size);
        Assert.Equal("http://example.com/start.html", entry.Referer);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not an apache log")]
    [InlineData("127.0.0.1 - - [bad-date] \"GET / HTTP/1.1\" 200 12 \"-\" \"-\"")]
    public void RejectsInvalidLines(string line)
    {
        Assert.False(ApacheLogParser.TryParse(line, out var entry));
        Assert.Null(entry);
    }

    [Fact]
    public void ParsesDashSizeAsZero()
    {
        const string line = "10.0.0.1 - - [10/Oct/2000:13:55:36 -0700] \"POST /login HTTP/1.1\" 401 - \"-\" \"-\"";

        Assert.True(ApacheLogParser.TryParse(line, out var entry));
        Assert.NotNull(entry);
        Assert.Equal(0, entry.Size);
        Assert.Null(entry.Referer);
    }
}
