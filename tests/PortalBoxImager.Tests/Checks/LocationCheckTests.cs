using PortalBoxImager.Core.Checks;
using PortalBoxImager.Core.Profiles;
using PortalBoxImager.Tests.Profiles;

namespace PortalBoxImager.Tests.Checks;

public sealed class LocationCheckTests
{
    // What a box set up for Samples.Personal holds.
    private static readonly BoxLocation PersonalBox =
        new("https://portal.example.edu", "ExampleNet", WifiSecurity.Wpa2Personal, true, "ACherniske/portalbox-firmware", false);

    private static readonly SiteProfile[] Saved = [Samples.Enterprise, Samples.Personal];

    [Fact]
    public void AllFieldsEqual_GivesTheSite() =>
        Assert.Same(Samples.Personal, LocationCheck.Match(PersonalBox, Saved));

    [Fact]
    public void Enterprise_GivesTheSite() =>
        Assert.Same(
            Samples.Enterprise,
            LocationCheck.Match(new("https://portal.example.edu/lab", "ExampleNet-Secure", WifiSecurity.Ttls, false, "owner/repo", true), Saved));

    [Theory]
    [InlineData("https://portal.example.edu/")]
    public void TrailingSlash_Ignored(string url) =>
        Assert.Same(Samples.Personal, LocationCheck.Match(PersonalBox with { Url = url }, Saved));

    [Fact]
    public void SavedUrlWithSlash_BoxWithout_StillMatches()
    {
        var site = Samples.Personal with { ServerUrl = "https://portal.example.edu/" };

        Assert.Same(site, LocationCheck.Match(PersonalBox, [site]));
    }

    public static TheoryData<BoxLocation> OneFieldDiffers() =>
    [
        PersonalBox with { Url = "https://other.example.edu" },
        PersonalBox with { Ssid = "OtherNet" },
        PersonalBox with { Ssid = "examplenet" },
        PersonalBox with { Security = WifiSecurity.Wpa3Personal },
        PersonalBox with { Security = null },
        PersonalBox with { OtaEnabled = false },
        PersonalBox with { Repository = "someone/fork" },
        PersonalBox with { Url = null },
    ];

    [Theory]
    [MemberData(nameof(OneFieldDiffers))]
    public void OneFieldDiffers_NoMatch(BoxLocation box) =>
        Assert.Null(LocationCheck.Match(box, Saved));

    [Fact]
    public void TwoSavedLocationsMatch_NoMatch() =>
        Assert.Null(LocationCheck.Match(PersonalBox, [Samples.Personal, Samples.Personal with { Id = "copy", Name = "Copy" }]));

    [Fact]
    public void NothingSaved_NoMatch() =>
        Assert.Null(LocationCheck.Match(PersonalBox, []));

    // ---- Describe

    [Fact]
    public void Describe_Personal() =>
        Assert.Equal("portal.example.edu · ExampleNet (WPA2) · updates on from ACherniske/portalbox-firmware", LocationCheck.Describe(PersonalBox));

    [Fact]
    public void Describe_EnterpriseWithPath_UpdatesOff() =>
        Assert.Equal(
            "portal.example.edu/lab · ExampleNet-Secure (TTLS) · updates off",
            LocationCheck.Describe(new("https://portal.example.edu/lab/", "ExampleNet-Secure", WifiSecurity.Ttls, false, "owner/repo", true)));

    [Theory]
    [InlineData(WifiSecurity.Peap)]
    [InlineData(WifiSecurity.Ttls)]
    public void Describe_EnterpriseWithoutCaCert_SaysSo(WifiSecurity security) =>
        Assert.Contains(
            "ExampleNet-Secure (" + (security == WifiSecurity.Peap ? "PEAP" : "TTLS") + ", no CA certificate) · ",
            LocationCheck.Describe(new("https://portal.example.edu", "ExampleNet-Secure", security, false, null, false)));

    [Fact]
    public void Describe_PersonalWithoutCaCert_SaysNothingOfIt() =>
        Assert.DoesNotContain("CA certificate", LocationCheck.Describe(PersonalBox with { HasCaCert = false }));

    [Theory]
    [InlineData(WifiSecurity.Wpa3Personal, "WPA3")]
    [InlineData(WifiSecurity.Peap, "PEAP")]
    public void Describe_Security(WifiSecurity security, string text) =>
        Assert.Contains($"ExampleNet ({text})", LocationCheck.Describe(PersonalBox with { Security = security, HasCaCert = true }));

    [Fact]
    public void Describe_UnknownSecurity_NameOnly() =>
        Assert.Equal(
            "portal.example.edu · ExampleNet · updates off",
            LocationCheck.Describe(PersonalBox with { Security = null, OtaEnabled = false }));

    [Fact]
    public void Describe_EmptyUrl_SaysTestCards() =>
        Assert.StartsWith("Test cards (no server) · ", LocationCheck.Describe(PersonalBox with { Url = "" }));

    [Fact]
    public void Describe_NothingSet() =>
        Assert.Equal(
            "No server set · No WiFi set · updates off",
            LocationCheck.Describe(new BoxLocation(null, null, null, false, null, false)));

    [Fact]
    public void Describe_UpdatesOnWithoutRepository() =>
        Assert.EndsWith(" · updates on", LocationCheck.Describe(PersonalBox with { Repository = null }));
}
