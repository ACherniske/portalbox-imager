using PortalBoxImager.Core.Checks;

namespace PortalBoxImager.Tests.Checks;

public sealed class BoxLogLinesTests
{
    private static readonly TimeZoneInfo Utc = TimeZoneInfo.Utc;

    private static readonly TimeZoneInfo PlusTwo = TimeZoneInfo.CreateCustomTimeZone("plus2", TimeSpan.FromHours(2), "plus2", "plus2");

    [Fact]
    public void SecondsSince2000_BecomeLocalTime()
    {
        // 2026-11-26 01:13:57 UTC is 848_970_837 s after 2000-01-01.
        Assert.Equal(["2026-11-26 01:13:57 server startup: ok"], BoxLogLines.Tail("848970837 server startup: ok\n", 50, Utc));
        Assert.Equal(["2026-11-26 03:13:57 server startup: ok"], BoxLogLines.Tail("848970837 server startup: ok\n", 50, PlusTwo));
    }

    [Fact]
    public void BeforeTheClockIsSet_StillConverted() =>
        Assert.Equal(["2000-01-01 00:00:05 boot start"], BoxLogLines.Tail("5 boot start", 50, Utc));

    [Fact]
    public void OtherLines_Unchanged_CrlfAndNonAscii()
    {
        var text = "Traceback (most recent call last):\r\n  File \"main.py\", line 3\r\n12 wifi joined Café\r\n";

        Assert.Equal(
            ["Traceback (most recent call last):", "  File \"main.py\", line 3", "2000-01-01 00:00:12 wifi joined Café"],
            BoxLogLines.Tail(text, 50, Utc));
    }

    [Theory]
    [InlineData("12345678901234567890 too big")]
    [InlineData("99999999999 past year 5000")]
    [InlineData("12x boot")]
    [InlineData("-5 boot")]
    [InlineData("42")]
    public void NotATimestamp_Unchanged(string line) =>
        Assert.Equal([line], BoxLogLines.Tail(line + "\n", 50, Utc));

    [Fact]
    public void TakesTheLastCount()
    {
        var text = string.Concat(Enumerable.Range(1, 60).Select(i => $"line {i}\n"));

        var tail = BoxLogLines.Tail(text, 50, Utc);

        Assert.Equal(50, tail.Count);
        Assert.Equal(("line 11", "line 60"), (tail[0], tail[^1]));
    }

    [Fact]
    public void Empty_NoLines() =>
        Assert.Empty(BoxLogLines.Tail("", 50, Utc));
}
