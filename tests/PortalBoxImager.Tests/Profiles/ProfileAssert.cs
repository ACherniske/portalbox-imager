using PortalBoxImager.Core.Profiles;

namespace PortalBoxImager.Tests.Profiles;

/// <summary>Value equality for profiles, including their lists and dictionaries.</summary>
public static class ProfileAssert
{
    public static void Equal(SiteProfile expected, SiteProfile actual)
    {
        IReadOnlyList<string> none = Array.Empty<string>();
        Assert.Equal(expected.Ota.Ignore, actual.Ota.Ignore);
        Assert.Equal(expected with { Ota = expected.Ota with { Ignore = none } }, actual with { Ota = actual.Ota with { Ignore = none } });
    }

    public static void Equal(HardwareProfile expected, HardwareProfile actual)
    {
        Assert.Equal(expected.Id, actual.Id);
        Assert.Equal(expected.Name, actual.Name);
        Assert.Equal(expected.Pins.ToArray(), actual.Pins.ToArray());
        Assert.Equal(expected.Settings.ToArray(), actual.Settings.ToArray());
    }
}
