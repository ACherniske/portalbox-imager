using System.Text;
using PortalBoxImager.Core;
using PortalBoxImager.Core.Box;
using PortalBoxImager.Core.Deploy;
using PortalBoxImager.Core.Logging;
using PortalBoxImager.Core.Serial;

namespace PortalBoxImager.Tests.Serial;

public class SerialPortLinkTests
{
    private const int FileNotFound = unchecked((int)0x80070002);
    private const int PathNotFound = unchecked((int)0x80070003);
    private const int GenFailure = unchecked((int)0x8007001F);

    // ---- MapOpenError ----

    [Fact]
    public void MapOpenError_AccessDenied_IsPortBusy()
    {
        var cause = new UnauthorizedAccessException("Access to the port 'COM16' is denied.");

        var e = Assert.IsType<PortBusyException>(SerialPortLink.MapOpenError(cause, "COM16"));

        Assert.Equal("Another program is using COM16.", e.Message);
        Assert.Same(cause, e.InnerException);
    }

    [Theory]
    [InlineData(FileNotFound)]
    [InlineData(PathNotFound)]
    public void MapOpenError_PortMissing_IsDisconnected(int hresult)
    {
        var cause = new IOException("The port 'COM16' does not exist.", hresult);

        var e = Assert.IsType<BoxDisconnectedException>(SerialPortLink.MapOpenError(cause, "COM16"));

        Assert.Same(cause, e.InnerException);
    }

    [Fact]
    public void MapOpenError_FileNotFoundException_IsDisconnected() =>
        Assert.IsType<BoxDisconnectedException>(SerialPortLink.MapOpenError(new FileNotFoundException(), "COM16"));

    [Theory]
    [InlineData(GenFailure)]                       // "A device attached to the system is not functioning."
    [InlineData(unchecked((int)0x80070079))]       // semaphore timeout
    public void MapOpenError_OtherIOError_AsksForAReplug(int hresult)
    {
        var cause = new IOException("driver said no", hresult);

        var e = Assert.IsType<PortOpenFailedException>(SerialPortLink.MapOpenError(cause, "COM16"));

        Assert.Equal("Windows could not open COM16.", e.Message);
        Assert.Equal("Unplug the box, plug it back in, then press Try again.", e.NextAction);
        Assert.Same(cause, e.InnerException);
    }

    [Fact]
    public void MapOpenError_OtherException_NotMapped() =>
        Assert.Null(SerialPortLink.MapOpenError(new ArgumentException("bad name"), "COM16"));

    // ---- MapLinkError ----

    public static TheoryData<Exception> PortGone => new()
    {
        new IOException("The device does not recognize the command.", GenFailure),
        new InvalidOperationException("The port is closed."),
        new UnauthorizedAccessException("Access to the port 'COM16' is denied."),
        new TimeoutException("The write timed out."),
        new ObjectDisposedException("SerialPort"),
    };

    [Theory]
    [MemberData(nameof(PortGone))]
    public void MapLinkError_PortGone_IsDisconnected(Exception cause)
    {
        var e = Assert.IsType<BoxDisconnectedException>(SerialPortLink.MapLinkError(cause));
        Assert.Same(cause, e.InnerException);
    }

    public static TheoryData<Exception> NotPortFailures => new()
    {
        new OperationCanceledException(),
        new TaskCanceledException(),
        new ImagerException("x", "y"),
        new ArgumentException("x"),
    };

    [Theory]
    [MemberData(nameof(NotPortFailures))]
    public void MapLinkError_OtherFailures_NotMapped(Exception cause) =>
        Assert.Null(SerialPortLink.MapLinkError(cause));

    // ---- A link whose port has closed (what a pulled cable leaves behind) ----

    private static SerialPortLink ClosedLink() => new(new System.IO.Ports.SerialPort("COM250"));

    [Fact]
    public async Task ClosedPort_Read_IsDisconnected() =>
        await Assert.ThrowsAsync<BoxDisconnectedException>(() =>
            ClosedLink().ReadAsync(TimeSpan.FromMilliseconds(50), TestContext.Current.CancellationToken));

    [Fact]
    public async Task ClosedPort_Write_IsDisconnected() =>
        await Assert.ThrowsAsync<BoxDisconnectedException>(() =>
            ClosedLink().WriteAsync(new byte[] { 3 }, TestContext.Current.CancellationToken));

    [Fact]
    public void ClosedPort_Reset_IsDisconnected() =>
        Assert.Throws<BoxDisconnectedException>(ClosedLink().PulseReset);

    [Fact]
    public async Task ClosedPort_Dispose_DoesNotThrow() =>
        await ClosedLink().DisposeAsync();

    // ---- The real factory on this PC ----

    [Fact]
    public void Factory_PortThatDoesNotExist_IsDisconnected()
    {
        var e = Assert.Throws<BoxDisconnectedException>(() => { new SerialPortLinkFactory().Open("COM250"); });
        Assert.IsAssignableFrom<IOException>(e.InnerException);
    }

    // ---- Bench: the owner's board (PORTBOX_PORT=COM16) ----

    private static string BenchPort()
    {
        var port = Environment.GetEnvironmentVariable("PORTBOX_PORT");
        Assert.SkipWhen(string.IsNullOrEmpty(port), "set PORTBOX_PORT=COMn with a box on the UART connector to run");
        return port!;
    }

    private static void Say(string text) => TestContext.Current.TestOutputHelper?.WriteLine(text);

    private static async Task<T> WithRepl<T>(string port, Func<RawRepl, CancellationToken, Task<T>> body)
    {
        var dir = Directory.CreateTempSubdirectory("pbi-bench-").FullName;
        try
        {
            using var log = new RunLog(Path.Combine(dir, "run.log"));
            await using var link = new SerialPortLinkFactory().Open(port);
            var repl = new RawRepl(link, log);
            var ct = TestContext.Current.CancellationToken;
            try
            {
                await repl.StopAtReplAsync(ct);
                return await body(repl, ct);
            }
            finally
            {
                await repl.LeaveRawAsync(ct);
                Say(string.Join("\n", log.Lines));
            }
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact, Trait("bench", "box")]
    public async Task Bench_ReadBoxOnRealBoard()
    {
        var port = BenchPort();

        var info = await WithRepl(port, async (repl, ct) =>
            BoxInfo.Parse(await repl.ExecAsync(BoxScripts.ReadBox(), TimeSpan.FromSeconds(20), ct)));

        Say($"mpy {info.MpyRaw} -> {info.MpyVersion}; version {info.Version ?? "(none)"}; files: {string.Join(", ", info.Files.Keys)}");
        Assert.Equal("6.3", info.MpyVersion);
    }

    [Fact, Trait("bench", "box")]
    public async Task Bench_LongCommandArrivesWhole()
    {
        var port = BenchPort();
        // 4000 ASCII bytes and 2000 two-byte characters: many 256-byte chunks, some split mid-character.
        var code = new StringBuilder()
            .Append("a = '").Append('a', 4000).Append("'\n")
            .Append("b = '").Append('é', 2000).Append("'\n")
            .Append("print(len(a), len(b), len(b.encode()))")
            .ToString();

        var stdout = await WithRepl(port, (repl, ct) => repl.ExecAsync(new BoxCommand(code), TimeSpan.FromSeconds(20), ct));

        Assert.Equal("4000 2000 4000", stdout.Trim());
    }

    [Fact, Trait("bench", "box")]
    public void Bench_FinderSeesTheBoard()
    {
        var port = BenchPort();
        var finder = new PortFinder();

        var ports = finder.List();

        foreach (var p in ports)
            Say(p.ToString());
        var board = Assert.Single(ports, p => p.PortName == port);
        Assert.Equal(board, finder.Find(board));
    }
}
