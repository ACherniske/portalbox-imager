using System.Globalization;
using PortalBoxImager.Core.Flashing;

namespace PortalBoxImager.Tests.Flashing;

public class EsptoolOutputTests
{
    [Theory]
    [InlineData("write-flash")]
    [InlineData("write-flash-460800")]
    public void Percent_ParsesEveryProgressLineOfRealCapture(string capture)
    {
        var lines = EsptoolCapture.Lines(capture);
        var progress = lines.Where(l => l.StartsWith("Writing at ", StringComparison.Ordinal)).ToList();
        var percents = progress.Select(EsptoolOutput.Percent).ToList();

        Assert.Equal(72, progress.Count);
        Assert.All(percents, p => Assert.NotNull(p));
        Assert.Equal(1.4, percents[0]);
        Assert.Equal(100.0, percents[^1]);
        for (var i = 1; i < percents.Count; i++)
            Assert.True(percents[i] >= percents[i - 1], $"line {i}: {percents[i]} < {percents[i - 1]}");
        Assert.All(lines.Except(progress), l => Assert.Null(EsptoolOutput.Percent(l)));
    }

    [Fact]
    public void Percent_IgnoresTheCurrentCulture()
    {
        var saved = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("de-DE");
        try
        {
            Assert.Equal(2.8, EsptoolOutput.Percent("Writing at 0x0001ab49 >                                2.8% 32.00kB/1.12MB [2s] "));
        }
        finally
        {
            CultureInfo.CurrentCulture = saved;
        }
    }

    [Theory]
    [InlineData("Wrote 1786592 bytes (1171026 compressed) at 0x00000000 in 26.7 seconds (535.0 kbit/s).")]
    [InlineData("Writing at 0x0001ab49")]
    [InlineData("esptool: Writing at 0x0001ab49 > 2.8% 32.00kB/1.12MB")]
    [InlineData("Writing at 0xZZ > 2.8% 32.00kB/1.12MB")]
    public void Percent_OtherLines_Null(string line) => Assert.Null(EsptoolOutput.Percent(line));

    [Fact]
    public void Parse_CannotConnectOutput_RaisesCannotConnect()
    {
        var failures = EsptoolCapture.Lines("cannot-connect").Select(EsptoolOutput.Failure).ToList();

        Assert.Contains(FlashFailure.CannotConnect, failures.Cast<FlashFailure?>());
        Assert.DoesNotContain(FlashFailure.PortBusy, failures.Cast<FlashFailure?>());
    }

    [Fact]
    public void Parse_InvalidHeadOfPacket_RaisesCannotConnect() =>
        Assert.Equal(FlashFailure.CannotConnect, EsptoolOutput.Failure(
            "ERROR: A fatal error occurred: Failed to connect to ESP32-S3: Invalid head of packet (0x08)"));

    [Fact]
    public void Parse_PortBusyOutput_RaisesPortBusy()
    {
        var lines = EsptoolCapture.Lines("port-busy");

        Assert.Contains(FlashFailure.PortBusy, lines.Select(EsptoolOutput.Failure).Cast<FlashFailure?>());
        Assert.DoesNotContain(FlashFailure.CannotConnect, lines.Select(EsptoolOutput.Failure).Cast<FlashFailure?>());
        Assert.DoesNotContain(lines, EsptoolOutput.IsPortGone);
    }

    [Fact]
    public void Parse_PortMissingOutput_IsPortGone()
    {
        var lines = EsptoolCapture.Lines("port-missing");

        Assert.Contains(lines, EsptoolOutput.IsPortGone);
        Assert.All(lines, l => Assert.Null(EsptoolOutput.Failure(l)));
    }

    // pyserial reports a cable pulled mid-run as PermissionError(13) too, but not while opening the port.
    public const string LostMidWrite =
        "A serial exception error occurred: ClearCommError failed (PermissionError(13, 'The device does not recognize the command.', None, 22))";

    [Theory]
    [InlineData(LostMidWrite)]
    [InlineData("A serial exception error occurred: WriteFile failed (PermissionError(13, 'The device does not recognize the command.', None, 22))")]
    public void Parse_PermissionErrorAfterOpen_IsPortGoneNotBusy(string line)
    {
        Assert.Null(EsptoolOutput.Failure(line));
        Assert.True(EsptoolOutput.IsPortGone(line));
    }

    [Theory]
    [InlineData("write-flash")]
    [InlineData("write-flash-460800")]
    [InlineData("erase-flash")]
    [InlineData("cannot-connect")]
    [InlineData("port-busy")]
    public void IsPortGone_FalseOutsidePortMissing(string capture) =>
        Assert.DoesNotContain(EsptoolCapture.Lines(capture), EsptoolOutput.IsPortGone);

    [Theory]
    [InlineData("write-flash")]
    [InlineData("write-flash-460800")]
    [InlineData("erase-flash")]
    public void Failure_NullOnSuccessfulCaptures(string capture) =>
        Assert.All(EsptoolCapture.Lines(capture), l => Assert.Null(EsptoolOutput.Failure(l)));

    [Theory]
    [InlineData("write-flash")]
    [InlineData("write-flash-460800")]
    public void IsVerified_MatchesOnlyTheHashLine(string capture)
    {
        var verified = EsptoolCapture.Lines(capture).Where(EsptoolOutput.IsVerified).ToList();

        Assert.Equal(["Hash of data verified."], verified);
    }

    [Theory]
    [InlineData("erase-flash")]
    [InlineData("cannot-connect")]
    public void IsVerified_FalseElsewhere(string capture) =>
        Assert.DoesNotContain(EsptoolCapture.Lines(capture), EsptoolOutput.IsVerified);

    [Fact]
    public void IsErased_MatchesOnlyTheErasedLine()
    {
        var erased = EsptoolCapture.Lines("erase-flash").Where(EsptoolOutput.IsErased).ToList();

        Assert.Equal(["Flash memory erased successfully in 13.3 seconds."], erased);
        Assert.DoesNotContain(EsptoolCapture.Lines("write-flash"), EsptoolOutput.IsErased);
    }

    [Theory]
    [InlineData("ERROR: Hash of data verified.")]
    [InlineData("ERROR: Flash memory erased successfully")]
    public void SuccessLines_MustStartTheLine(string line)
    {
        Assert.False(EsptoolOutput.IsVerified(line));
        Assert.False(EsptoolOutput.IsErased(line));
    }
}
