using System.Text.RegularExpressions;
using PortalBoxImager.Core.Logging;

namespace PortalBoxImager.Tests.Logging;

public sealed class RunLogTests : IDisposable
{
    private readonly string dir = Directory.CreateTempSubdirectory("pbi-log-").FullName;
    private string Tmp => Path.Combine(dir, "logs", "run.log");

    public void Dispose() => Directory.Delete(dir, recursive: true);

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }

    private string FileText()
    {
        using var s = new FileStream(Tmp, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        return new StreamReader(s).ReadToEnd();
    }

    [Fact]
    public void RunLog_RedactsRawAndEscapedSecret()
    {
        using (var log = new RunLog(Tmp))
        {
            log.AddSecret("p\"w");
            log.Write("c.set_wpa2_psk(\"ExampleNet\", \"p\\\"w\", None)");
            log.Write("raw p\"w");
        }

        var file = File.ReadAllText(Tmp);
        Assert.DoesNotContain("p\\\"w", file);
        Assert.DoesNotContain("p\"w", file);
        Assert.Equal(2, Regex.Matches(file, @"\*\*\*").Count);
    }

    [Fact]
    public void Write_TimestampsEachLine_InFileLinesAndEvent()
    {
        var at = new DateTimeOffset(2026, 11, 24, 9, 5, 7, 42, TimeSpan.Zero);
        using var log = new RunLog(Tmp, new FixedTime(at));
        var seen = new List<string>();
        log.LineWritten += seen.Add;

        log.Write("hello");

        Assert.Equal(["09:05:07.042 hello"], log.Lines);
        Assert.Equal(["09:05:07.042 hello"], seen);
        Assert.Equal("09:05:07.042 hello" + Environment.NewLine, FileText());
    }

    [Fact]
    public void Write_RedactsBeforeLinesAndEvent()
    {
        using var log = new RunLog(Tmp);
        var seen = new List<string>();
        log.LineWritten += seen.Add;
        log.AddSecret("tok\\en");

        log.Write("token=\"tok\\\\en\" raw=tok\\en");

        Assert.EndsWith(" token=\"***\" raw=***", Assert.Single(log.Lines));
        Assert.EndsWith(" token=\"***\" raw=***", Assert.Single(seen));
    }

    [Fact]
    public void Write_FileIsReadableWhileOpen_AndFlushedPerLine()
    {
        using var log = new RunLog(Tmp);
        log.Write("first");
        Assert.EndsWith(" first" + Environment.NewLine, FileText());
    }

    [Fact]
    public void Write_MultiLine_RedactsSecretSpanningLines_AndStampsEachLine()
    {
        using var log = new RunLog(Tmp);
        log.AddSecret("pa\nss");

        log.Write("a = \"pa\\nss\"\nb = pa\nss\nc");

        Assert.Equal(3, log.Lines.Count);
        Assert.All(log.Lines, l => Assert.Matches(@"^\d\d:\d\d:\d\d\.\d{3} ", l));
        Assert.EndsWith(" a = \"***\"", log.Lines[0]);
        Assert.EndsWith(" b = ***", log.Lines[1]);
        Assert.EndsWith(" c", log.Lines[2]);
    }

    [Fact]
    public void Write_CrLfInText_SplitsCleanly()
    {
        using var log = new RunLog(Tmp);
        log.Write("one\r\ntwo\r\n");
        Assert.Equal(3, log.Lines.Count);
        Assert.EndsWith(" one", log.Lines[0]);
        Assert.EndsWith(" two", log.Lines[1]);
        Assert.DoesNotContain(log.Lines, l => l.Contains('\r', StringComparison.Ordinal));
    }

    [Fact]
    public void AddSecret_OverlappingSecrets_LongerRedactedWhole()
    {
        using var log = new RunLog(Tmp);
        log.AddSecret("abc");
        log.AddSecret("xxabcxx");

        log.Write("xxabcxx abc");

        Assert.EndsWith(" *** ***", Assert.Single(log.Lines));
    }

    [Theory]
    [InlineData(""), InlineData(null)]
    public void AddSecret_EmptyOrNull_Ignored(string? secret)
    {
        using var log = new RunLog(Tmp);
        log.AddSecret(secret!);

        log.Write("nothing secret");

        Assert.EndsWith(" nothing secret", Assert.Single(log.Lines));
    }

    [Fact]
    public void AddSecret_LoneSurrogate_StillRedactsRaw()
    {
        using var log = new RunLog(Tmp);
        log.AddSecret("x\ud800y");

        log.Write("is x\ud800y");

        Assert.EndsWith(" is ***", Assert.Single(log.Lines));
    }

    [Fact]
    public void Lines_IsASnapshot()
    {
        using var log = new RunLog(Tmp);
        log.Write("one");
        var before = log.Lines;
        log.Write("two");
        Assert.Single(before);
        Assert.Equal(2, log.Lines.Count);
    }

    [Fact]
    public void Constructor_AppendsToExistingFile()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Tmp)!);
        File.WriteAllText(Tmp, "earlier\n");
        using (var log = new RunLog(Tmp))
            log.Write("later");
        Assert.StartsWith("earlier\n", File.ReadAllText(Tmp));
        Assert.EndsWith(" later" + Environment.NewLine, File.ReadAllText(Tmp));
    }

    [Fact]
    public void Write_FromManyThreads_KeepsEveryLineWhole()
    {
        using (var log = new RunLog(Tmp))
            Parallel.For(0, 200, i => log.Write($"line {i:000} end"));

        var lines = File.ReadAllLines(Tmp);
        Assert.Equal(200, lines.Length);
        Assert.All(lines, l => Assert.Matches(@"^\d\d:\d\d:\d\d\.\d{3} line \d{3} end$", l));
        Assert.Equal(200, lines.Select(l => l[^7..^4]).Distinct().Count());
    }
}
