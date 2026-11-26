using PortalBoxImager.Core.Flashing;
using PortalBoxImager.Core.Logging;
using PortalBoxImager.Core.Profiles;
using PortalBoxImager.Core.Serial;
using PortalBoxImager.Tests.Fakes;

namespace PortalBoxImager.Tests.Flashing;

/// <summary>The embedded esptool.exe run for real, on a port that does not exist (no board needed).</summary>
public sealed class RealEsptoolTests : IDisposable
{
    private readonly string dir = Directory.CreateTempSubdirectory("pbi-esptool-").FullName;

    public void Dispose() => Directory.Delete(dir, recursive: true);

    [Fact]
    public async Task Write_ToMissingPort_IsDisconnected()
    {
        var exe = await EsptoolInstaller.EnsureAsync(new AppPaths(Path.Combine(dir, "r"), Path.Combine(dir, "l")));
        var flasher = new EsptoolFlasher(new ProcessRunner(), exe);
        using var log = new RunLog(Path.Combine(dir, "run.log"));
        var firmware = Path.Combine(dir, "fw.bin");
        File.WriteAllBytes(firmware, [0xE9, 0, 0, 0]); // esptool checks the file exists before opening the port

        await Assert.ThrowsAsync<BoxDisconnectedException>(() =>
            flasher.WriteAsync("COM239", firmware, log, new RecordingFlashProgress(), CancellationToken.None));

        Assert.Contains(log.Lines, l => l.EndsWith("esptool: esptool v5.6.0", StringComparison.Ordinal));
        Assert.Contains(log.Lines, l => l.EndsWith("esptool exited with code 2.", StringComparison.Ordinal));
    }
}
