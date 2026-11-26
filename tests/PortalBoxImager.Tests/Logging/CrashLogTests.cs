using PortalBoxImager.Core;
using PortalBoxImager.Core.Logging;

namespace PortalBoxImager.Tests.Logging;

/// <summary>The last-resort handler's log: what went wrong and where, never a secret.</summary>
public sealed class CrashLogTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 11, 26, 10, 15, 0, TimeSpan.Zero);

    private readonly string dir = Directory.CreateTempSubdirectory("pbi-crash-").FullName;

    private string Logs => Path.Combine(dir, "logs");

    public void Dispose() => Directory.Delete(dir, recursive: true);

    private static Exception Thrown(Func<Exception> make)
    {
        try
        {
            throw make();
        }
        catch (Exception e)
        {
            return e;
        }
    }

    [Fact]
    public void Write_NamedByTime_HoldsTheTypeAndWhere()
    {
        var path = CrashLog.Write(Logs, Thrown(() => new InvalidOperationException("boom")), Now);

        Assert.Equal(Path.Combine(Logs, "20261126-101500-crash.log"), path);
        var text = File.ReadAllText(path!);
        Assert.Contains("System.InvalidOperationException", text);
        Assert.Contains("CrashLogTests.Thrown", text);
    }

    // Any message could carry a value the person typed; only the tool's own messages are written.
    [Fact]
    public void Write_LeavesOutOtherMessages()
    {
        var path = CrashLog.Write(Logs, Thrown(() => new ArgumentException("bad value S3cret-pw")), Now);

        Assert.DoesNotContain("S3cret-pw", File.ReadAllText(path!));
    }

    [Fact]
    public void Write_ImagerException_KeepsItsMessage_AndTheInnerType()
    {
        var e = Thrown(() => new ImagerException("Cannot save the location file a.json.", "Close it.", new IOException("in use")));

        var text = File.ReadAllText(CrashLog.Write(Logs, e, Now)!);

        Assert.Contains("Cannot save the location file a.json. Close it.", text);
        Assert.Contains("System.IO.IOException", text);
        Assert.DoesNotContain("in use", text);
    }

    [Fact]
    public void Write_FolderCannotBeWritten_ReturnsNull()
    {
        File.WriteAllText(Logs, "");

        Assert.Null(CrashLog.Write(Logs, new InvalidOperationException(), Now));
    }
}
