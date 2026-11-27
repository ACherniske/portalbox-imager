using System.Text;
using PortalBoxImager.Core;
using PortalBoxImager.Core.Box;
using PortalBoxImager.Core.Checks;
using PortalBoxImager.Core.Profiles;
using PortalBoxImager.Tests.Runs;

namespace PortalBoxImager.Tests.Box;

public sealed class CheckScriptsTests : IDisposable
{
    private const string Secret = "SECRETVALUE";

    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(15);

    private readonly string root = Directory.CreateTempSubdirectory("pbi-check-").FullName;

    public void Dispose() => Directory.Delete(root, recursive: true);

    private void Put(string path, byte[] data)
    {
        var full = Path.Combine(root, path.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllBytes(full, data);
    }

    private void Put(string path, string text) => Put(path, Encoding.UTF8.GetBytes(text));

    private static string WifiJson(int type, string ssid = "Café", string? eap = null) =>
        $$"""
        {"ssid": "{{ssid}}", "network_type": {{type}}, "bssid": null, "eap_method": {{(eap is null ? "null" : $"\"{eap}\"")}},
         "username": "jdoe", "password_encrypted": "{{Secret}}", "password_hash": "{{Secret}}",
         "psk_encrypted": "{{Secret}}", "psk_hash": "{{Secret}}", "private_key_password_hash": null, "timeout": 30}
        """;

    private const string OtaJson = """{"user": "ex", "repository": "fw", "token": "SECRETVALUE", "enabled": true, "ignore": []}""";

    private void PutFullBox()
    {
        Put("config/api_config.json", """{"url": "https://portal.example.edu"}""");
        Put("config/wifi_config.json", WifiJson(1));
        Put("config/ota_config.json", OtaJson);
        Put("ca-cert.pem", "-----BEGIN CERTIFICATE-----\n");
    }

    private string Run(BoxCommand command)
    {
        var run = Python.RunBox(root, command);
        Assert.True(run.ExitCode == 0, run.Stderr);
        return run.Stdout;
    }

    // ---- ReadLocation

    [Fact]
    public void ReadLocation_NamesNoSecretField()
    {
        var code = BoxScripts.ReadLocation().Code;

        foreach (var field in (string[])["psk", "password", "token", "private_key"])
            Assert.DoesNotContain(field, code, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ReadLocation_FullBox_ReadsEveryField_AndPrintsNoSecret()
    {
        Python.SkipIfMissing();
        PutFullBox();

        var output = Run(BoxScripts.ReadLocation());

        Assert.Equal(
            new BoxLocation("https://portal.example.edu", "Café", WifiSecurity.Wpa3Personal, true, "ex/fw", true),
            BoxLocation.Parse(output));
        Assert.DoesNotContain(Secret, output);
    }

    [Fact]
    public void ReadLocation_HalfSetUpBox_GivesNulls()
    {
        Python.SkipIfMissing();
        Put("main.py", "");

        Assert.Equal(new BoxLocation(null, null, null, false, null, false), BoxLocation.Parse(Run(BoxScripts.ReadLocation())));
    }

    [Fact]
    public void ReadLocation_DamagedFile_OnlyItsFieldsMissing()
    {
        Python.SkipIfMissing();
        PutFullBox();
        Put("config/wifi_config.json", "{not json");
        Put("config/ota_config.json", "[1, 2]");

        Assert.Equal(
            new BoxLocation("https://portal.example.edu", null, null, false, null, true),
            BoxLocation.Parse(Run(BoxScripts.ReadLocation())));
    }

    [Fact]
    public void ReadLocation_EmptyUrl_KeptForTestCards()
    {
        Python.SkipIfMissing();
        Put("config/api_config.json", """{"url": ""}""");

        Assert.Equal("", BoxLocation.Parse(Run(BoxScripts.ReadLocation())).Url);
    }

    [Theory]
    [InlineData(0, null, WifiSecurity.Wpa2Personal)]
    [InlineData(1, null, WifiSecurity.Wpa3Personal)]
    [InlineData(2, "PEAP", WifiSecurity.Peap)]
    [InlineData(2, "TTLS", WifiSecurity.Ttls)]
    [InlineData(2, "PWD", null)]
    [InlineData(7, null, null)]
    public void ReadLocation_Security(int type, string? eap, WifiSecurity? expected)
    {
        Python.SkipIfMissing();
        Put("config/wifi_config.json", WifiJson(type, eap: eap));

        Assert.Equal(expected, BoxLocation.Parse(Run(BoxScripts.ReadLocation())).Security);
    }

    [Fact]
    public void ReadLocation_UpdatesOffWithoutRepository()
    {
        Python.SkipIfMissing();
        Put("config/ota_config.json", """{"user": "", "repository": "", "enabled": false}""");

        var location = BoxLocation.Parse(Run(BoxScripts.ReadLocation()));

        Assert.Equal((false, null), (location.OtaEnabled, location.Repository));
    }

    // A hand-edited file is the box's business: a value of the wrong type reads as not set, as the firmware treats it.
    [Fact]
    public void ParseLocation_WrongTypes_ReadAsNotSet() =>
        Assert.Equal(
            new BoxLocation(null, null, null, false, null, false),
            BoxLocation.Parse("""@@LOC {"url": 5, "ssid": [], "network_type": "1", "eap_method": 2, "ota_enabled": 1, "ota_user": "ex", "ota_repository": 3, "ca_cert": "yes"}"""));

    [Theory]
    [InlineData("")]
    [InlineData("@@LOC {not json")]
    [InlineData("@@LOC [1]")]
    public void ParseLocation_Unexpected_Throws(string output)
    {
        var e = Assert.Throws<ImagerException>(() => BoxLocation.Parse(output));

        Assert.Equal("The box did not answer as expected.", e.Message);
    }

    // ---- ReadText

    [Fact]
    public void ReadText_RoundTripsEveryByte()
    {
        Python.SkipIfMissing();
        byte[] data = [.. "762000000 wifi Café\n"u8, 0xFF, 0x00, (byte)'\n'];
        Put("log/events.log", data);

        Assert.Equal(data, BoxText.Parse(Run(BoxScripts.ReadText("/log/events.log"))));
    }

    [Fact]
    public void ReadText_BiggerThanOneChunk()
    {
        Python.SkipIfMissing();
        var data = Enumerable.Range(0, 16_500).Select(i => (byte)(i % 251)).ToArray();
        Put("log/events.log", data);

        Assert.Equal(data, BoxText.Parse(Run(BoxScripts.ReadText("log/events.log"))));
    }

    [Fact]
    public void ReadText_EmptyFile_IsEmpty()
    {
        Python.SkipIfMissing();
        Put("log/events.log", []);

        var bytes = BoxText.Parse(Run(BoxScripts.ReadText("/log/events.log")));

        Assert.NotNull(bytes);
        Assert.Empty(bytes);
    }

    [Fact]
    public void ReadText_Missing_IsNull()
    {
        Python.SkipIfMissing();
        Put("main.py", "");

        Assert.Null(BoxText.Parse(Run(BoxScripts.ReadText("/log/events.log.1"))));
    }

    [Fact]
    public void ReadText_PathGoesThroughPyLiteral()
    {
        Python.SkipIfMissing();
        Put("it's café.txt", "x");

        Assert.Equal("x"u8.ToArray(), BoxText.Parse(Run(BoxScripts.ReadText("/it's café.txt"))));
    }

    [Theory]
    [InlineData("")]
    [InlineData("@@TEXT ***")]
    public void ParseText_Unexpected_Throws(string output) =>
        Assert.Equal("The box did not answer as expected.", Assert.Throws<ImagerException>(() => BoxText.Parse(output)).Message);

    // ---- the fake box answers as the real scripts do

    [Fact]
    public async Task FakeBox_AnswersLikeTheScripts()
    {
        Python.SkipIfMissing();
        PutFullBox();
        byte[] log = [.. "1 boot start\n"u8, 0xFF];
        Put("log/events.log", log);
        using var h = new RunHarness();
        foreach (var file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
            h.Box.Files[Path.GetRelativePath(root, file).Replace('\\', '/')] = File.ReadAllBytes(file);
        var ct = TestContext.Current.CancellationToken;
        var repl = await h.Context(RunHarness.Options()).Session.ReplAsync(ct);

        var location = await repl.ExecAsync(BoxScripts.ReadLocation(), Wait, ct);
        var text = await repl.ExecAsync(BoxScripts.ReadText("/log/events.log"), Wait, ct);
        var missing = await repl.ExecAsync(BoxScripts.ReadText("/log/events.log.1"), Wait, ct);

        Assert.Equal(BoxLocation.Parse(Run(BoxScripts.ReadLocation())), BoxLocation.Parse(location));
        Assert.Equal(log, BoxText.Parse(text));
        Assert.Null(BoxText.Parse(missing));
    }
}
