using PortalBoxImager.Core.Box;
using PortalBoxImager.Core.Profiles;

namespace PortalBoxImager.Tests.Profiles;

/// <summary>A record's text form ends up in logs and exception messages; it must never carry a secret.</summary>
public sealed class SecretTextTests
{
    [Fact]
    public void WifiSettings_Text_HidesPassword_KeepsTheRest()
    {
        var text = Samples.Enterprise.Wifi.ToString();

        Assert.DoesNotContain(Samples.Enterprise.Wifi.Password, text);
        Assert.Contains("Password = ***", text);
        Assert.Contains("Ssid = ExampleNet-Secure", text);
        Assert.Contains("Security = Ttls", text);
        Assert.Contains("Username = jdoe", text);
        Assert.Contains("Identity = anon@example.edu", text);
        Assert.Contains("Bssid = aa:bb:cc:dd:ee:ff", text);
    }

    [Fact]
    public void OtaSettings_Text_HidesToken_KeepsTheRest()
    {
        var text = Samples.Personal.Ota.ToString();

        Assert.DoesNotContain("ghp_example", text);
        Assert.Contains("Token = ***", text);
        Assert.Contains("Enabled = True", text);
        Assert.Contains("Repository = ACherniske/portalbox-firmware", text);
        Assert.Contains("/config/keep.txt", text);
    }

    [Fact]
    public void SiteProfile_Text_HidesBothSecrets()
    {
        var text = Samples.Personal.ToString();

        Assert.DoesNotContain("S3cret-pw", text);
        Assert.DoesNotContain("ghp_example", text);
        Assert.Contains("Example Makerspace", text);
    }

    [Fact]
    public void BoxCommand_Text_HidesCode()
    {
        var command = BoxScripts.WriteWifi(Samples.Personal.Wifi);

        var text = command.ToString();

        Assert.Contains("S3cret-pw", command.Code);
        Assert.DoesNotContain("S3cret-pw", text);
        Assert.DoesNotContain("ExampleNet", text);
        Assert.Contains($"{command.Code.Length} characters", text);
        Assert.Contains("Secrets = 1", text);
    }

    [Fact]
    public void Equality_StillCoversSecrets()
    {
        Assert.NotEqual(Samples.Personal.Wifi, Samples.Personal.Wifi with { Password = "other" });
        Assert.NotEqual(Samples.Personal.Ota, Samples.Personal.Ota with { Token = "other" });
    }
}
