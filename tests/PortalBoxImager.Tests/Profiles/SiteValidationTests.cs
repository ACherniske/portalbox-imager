using PortalBoxImager.Core.Profiles;
using PortalBoxImager.Tests.Server;

namespace PortalBoxImager.Tests.Profiles;

public sealed class SiteValidationTests
{
    private static readonly string CaPem = TestCerts.Root("Example Campus CA").ExportCertificatePem();

    private static SiteProfile Personal(string password = "S3cret-pw") =>
        Samples.Personal with { Wifi = Samples.Personal.Wifi with { Password = password } };

    private static SiteProfile Peap(string? username = "jdoe", string password = "pw", string? ca = null) =>
        Samples.Personal with
        {
            Wifi = new WifiSettings("ExampleNet-Secure", WifiSecurity.Peap, password, username, null, ca, null),
        };

    [Fact]
    public void Validate_GoodPersonalSite_NoErrors() => Assert.Empty(SiteProfile.Validate(Samples.Personal));

    [Fact]
    public void Validate_GoodEnterpriseSite_NoErrors() => Assert.Empty(SiteProfile.Validate(Peap(ca: CaPem)));

    [Theory]
    [InlineData("http://x")]
    [InlineData("portal.example.edu")]
    [InlineData("https://")]
    [InlineData("ftp://portal.example.edu")]
    public void Validate_NonHttpsUrl_Error(string url)
    {
        var errors = SiteProfile.Validate(Samples.Personal with { ServerUrl = url });

        Assert.Equal(["The Maker Portal address must be an https:// address, such as https://portal.example.edu."], errors);
    }

    [Theory]
    [InlineData("")]
    [InlineData("HTTPS://Portal.Example.edu/lab")]
    public void Validate_EmptyOrHttpsUrl_NoError(string url) =>
        Assert.Empty(SiteProfile.Validate(Samples.Personal with { ServerUrl = url }));

    [Fact]
    public void Validate_NoName_Error() =>
        Assert.Equal(["Give the location a name."], SiteProfile.Validate(Samples.Personal with { Name = "  " }));

    [Fact]
    public void Validate_EmptySsid_Error() =>
        Assert.Equal(["Enter the network name."], SiteProfile.Validate(Samples.Personal with { Wifi = Samples.Personal.Wifi with { Ssid = "" } }));

    [Fact]
    public void Validate_Ssid33Bytes_Error()
    {
        var ssid = new string('€', 11); // 3 bytes each in UTF-8

        var errors = SiteProfile.Validate(Samples.Personal with { Wifi = Samples.Personal.Wifi with { Ssid = ssid } });

        Assert.Equal(["The network name is 33 bytes; a box takes at most 32."], errors);
    }

    [Fact]
    public void Validate_Ssid32Bytes_NoError() =>
        Assert.Empty(SiteProfile.Validate(Samples.Personal with { Wifi = Samples.Personal.Wifi with { Ssid = new string('x', 32) } }));

    [Fact]
    public void Validate_ShortWpa2Password_Error() =>
        Assert.Equal(["A WPA2-Personal password must be 8 to 63 characters."], SiteProfile.Validate(Personal("1234567")));

    [Fact]
    public void Validate_LongWpa3Password_Error()
    {
        var site = Samples.Personal with
        {
            Wifi = Samples.Personal.Wifi with { Security = WifiSecurity.Wpa3Personal, Password = new string('p', 64) },
        };

        Assert.Equal(["A WPA3-Personal password must be 8 to 63 characters."], SiteProfile.Validate(site));
    }

    [Theory]
    [InlineData(8)]
    [InlineData(63)]
    public void Validate_PasswordAtTheLimits_NoError(int length) =>
        Assert.Empty(SiteProfile.Validate(Personal(new string('p', length))));

    [Fact]
    public void Validate_PeapWithoutCa_Error() =>
        Assert.Equal(["Choose the network's CA certificate."], SiteProfile.Validate(Peap(ca: null)));

    [Fact]
    public void Validate_PeapWithBrokenCa_Error() =>
        Assert.Equal(
            ["The CA certificate is not a PEM certificate."],
            SiteProfile.Validate(Peap(ca: "-----BEGIN CERTIFICATE-----\nMIIB\n-----END CERTIFICATE-----\n")));

    [Fact]
    public void Validate_EnterpriseWithoutUsernameOrPassword_Errors() =>
        Assert.Equal(
            ["Enter the WiFi username.", "Enter the WiFi password."],
            SiteProfile.Validate(Peap(username: " ", password: "", ca: CaPem)));

    [Fact]
    public void Validate_EnterprisePassword_HasNoLengthRule() =>
        Assert.Empty(SiteProfile.Validate(Peap(password: "x", ca: CaPem)));

    [Theory]
    [InlineData("portalbox-firmware")]
    [InlineData("a/b/c")]
    [InlineData("")]
    public void Validate_BadRepositoryWithUpdatesOn_Error(string repository) =>
        Assert.Equal(
            ["The update repository must be written owner/name, such as ACherniske/portalbox-firmware."],
            SiteProfile.Validate(Samples.Personal with { Ota = Samples.Personal.Ota with { Repository = repository } }));

    [Fact]
    public void Validate_BadRepositoryWithUpdatesOff_NoError() =>
        Assert.Empty(SiteProfile.Validate(Samples.Personal with { Ota = Samples.Personal.Ota with { Enabled = false, Repository = "" } }));

    [Theory]
    [InlineData("aa:bb:cc:dd:ee")]
    [InlineData("aabbccddeeff")]
    [InlineData("gg:bb:cc:dd:ee:ff")]
    public void Validate_BadBssid_Error(string bssid) =>
        Assert.Equal(
            ["The BSSID must look like aa:bb:cc:dd:ee:ff."],
            SiteProfile.Validate(Samples.Personal with { Wifi = Samples.Personal.Wifi with { Bssid = bssid } }));

    [Fact]
    public void Validate_GoodBssid_NoError() =>
        Assert.Empty(SiteProfile.Validate(Samples.Personal with { Wifi = Samples.Personal.Wifi with { Bssid = "AA:bb:cc:dd:ee:ff" } }));

    [Fact]
    public void Validate_EveryProblem_ListedInFormOrder()
    {
        var site = new SiteProfile(
            "x", "", "http://x",
            new WifiSettings("", WifiSecurity.Wpa2Personal, "", null, null, null, "zz"),
            new OtaSettings(true, "nope", "", []));

        Assert.Equal(
            [
                "Give the location a name.",
                "The Maker Portal address must be an https:// address, such as https://portal.example.edu.",
                "Enter the network name.",
                "A WPA2-Personal password must be 8 to 63 characters.",
                "The BSSID must look like aa:bb:cc:dd:ee:ff.",
                "The update repository must be written owner/name, such as ACherniske/portalbox-firmware.",
            ],
            SiteProfile.Validate(site));
    }
}
