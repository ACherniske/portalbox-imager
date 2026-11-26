using PortalBoxImager.Core;
using PortalBoxImager.Core.Wifi;

namespace PortalBoxImager.Tests.Fakes;

/// <summary>Gives <see cref="Reading"/>, or throws <see cref="Error"/> when it is set.</summary>
public sealed class FakePcWifi : IPcWifi
{
    public PcWifiReading Reading { get; set; } = new("ExampleNet", Core.Profiles.WifiSecurity.Wpa2Personal, null);

    public ImagerException? Error { get; set; }

    public int Reads { get; private set; }

    public Task<PcWifiReading> ReadAsync(CancellationToken ct)
    {
        Reads++;
        return Error is null ? Task.FromResult(Reading) : Task.FromException<PcWifiReading>(Error);
    }
}
