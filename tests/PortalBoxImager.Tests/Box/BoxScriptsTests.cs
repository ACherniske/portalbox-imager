using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using PortalBoxImager.Core;
using PortalBoxImager.Core.Box;
using PortalBoxImager.Core.Deploy;
using PortalBoxImager.Core.Profiles;

namespace PortalBoxImager.Tests.Box;

public sealed class BoxScriptsTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("pbi-box-").FullName;

    public void Dispose() => Directory.Delete(root, recursive: true);

    private string OnBox(string path) => Path.Combine(root, path.Replace('/', Path.DirectorySeparatorChar));

    private void Put(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(OnBox(path))!);
        File.WriteAllText(OnBox(path), text);
    }

    private static string BlobSha(byte[] data) =>
        Convert.ToHexStringLower(SHA1.HashData([.. Encoding.ASCII.GetBytes($"blob {data.Length}\0"), .. data]));

    private static PyRun Ok(PyRun run)
    {
        Assert.True(run.ExitCode == 0, run.Stderr);
        return run;
    }

    private static JsonElement Json(PyRun run) => JsonDocument.Parse(Assert.Single(run.Marked)).RootElement;

    private static IEnumerable<string> Base64Args(BoxCommand c) =>
        Regex.Matches(c.Code, "a2b_base64\\(\"([^\"]*)\"\\)").Select(m => m.Groups[1].Value);

    private static WifiSettings Wifi(WifiSecurity security, string? username = null, string? identity = null,
        string? bssid = null, string ssid = "ExampleNet") =>
        new(ssid, security, "p\"w", username, identity, null, bssid);

    // ---- ReadBox

    [Fact]
    public void ReadBox_ListsFilesWithBlobShas_SkipsBoxOwnedDirs()
    {
        Python.SkipIfMissing();
        Put("main.py", "print('hi')\n");
        Put("lib/a/b.mpy", "xyz");
        Put("config/pins.py", "LED = 1\n");
        foreach (var skipped in (string[])["tests/t.py", "log/events.log", "ota/prev/main.py", "sd/x"])
            Put(skipped, "skip");

        var info = BoxInfo.Parse(Ok(Python.RunBox(root, [BoxScripts.ReadBox()], mpy: 0x2106)).Stdout);

        Assert.Equal(
            new Dictionary<string, string>
            {
                ["main.py"] = BlobSha(Encoding.UTF8.GetBytes("print('hi')\n")),
                ["lib/a/b.mpy"] = BlobSha("xyz"u8.ToArray()),
                ["config/pins.py"] = BlobSha("LED = 1\n"u8.ToArray()),
            },
            info.Files.ToDictionary());
        Assert.Equal(0x2106, info.MpyRaw);
        Assert.Null(info.Version);
    }

    [Fact]
    public void ReadBox_FileLargerThanOneRead_HashesAllOfIt()
    {
        Python.SkipIfMissing();
        var data = new byte[5000];
        new Random(5).NextBytes(data);
        File.WriteAllBytes(OnBox("big.bin"), data);

        var info = BoxInfo.Parse(Ok(Python.RunBox(root, BoxScripts.ReadBox())).Stdout);

        Assert.Equal(BlobSha(data), info.Files["big.bin"]);
    }

    [Fact]
    public void ReadBox_ReadsVersionFromOtaState()
    {
        Python.SkipIfMissing();
        Put("ota/state.json", "{\"v\": 1, \"version\": \"v0.2.0\", \"trial\": false}");

        var info = BoxInfo.Parse(Ok(Python.RunBox(root, BoxScripts.ReadBox())).Stdout);

        Assert.Equal("v0.2.0", info.Version);
        Assert.Empty(info.Files);
    }

    [Theory]
    [InlineData("not json"), InlineData("{\"version\": 3}"), InlineData("[1]")]
    public void ReadBox_UnreadableOtaState_VersionIsNone(string state)
    {
        Python.SkipIfMissing();
        Put("ota/state.json", state);

        Assert.Null(BoxInfo.Parse(Ok(Python.RunBox(root, BoxScripts.ReadBox())).Stdout).Version);
    }

    // ---- MakeDirs, WriteFile, Remove, SetDevFlag

    [Fact]
    public void MakeDirs_CreatesEveryParent_ExistingIsFine()
    {
        Python.SkipIfMissing();
        Directory.CreateDirectory(OnBox("lib"));

        Ok(Python.RunBox(root, BoxScripts.MakeDirs(["lib/a/b/c.py", "/x/y.py", "top.py", "lib/z.py"])));

        Assert.True(Directory.Exists(OnBox("lib/a/b")));
        Assert.Empty(Directory.GetFileSystemEntries(OnBox("lib/a/b")));
        Assert.Empty(Directory.GetFileSystemEntries(OnBox("x")));
        Assert.Equal(["lib", "x"], Directory.GetDirectories(root).Select(Path.GetFileName).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void WriteFile_ChunksReassembleToSameBytes()
    {
        var data = new byte[5000];
        new Random(1).NextBytes(data);

        var commands = BoxScripts.WriteFile("lib/x.mpy", data, 1536).ToList();

        Assert.Equal(4, commands.Count);
        Assert.Equal(data, commands.SelectMany(c => Base64Args(c).Select(Convert.FromBase64String)).SelectMany(b => b).ToArray());
        Assert.Contains("\"wb\"", commands[0].Code);
        Assert.All(commands.Skip(1), c => Assert.Contains("\"ab\"", c.Code));
        Assert.All(commands.SkipLast(1), c => Assert.DoesNotContain("rename", c.Code));
        Assert.Contains("os.rename(\"/lib/x.mpy.part\", \"/lib/x.mpy\")", commands[^1].Code);
        Assert.All(commands, c => Assert.Empty(c.Secrets));
    }

    [Fact]
    public void WriteFile_OnTheBox_ReplacesTargetAndLeavesNoPart()
    {
        Python.SkipIfMissing();
        var data = new byte[4000];
        new Random(2).NextBytes(data);
        Put("lib/x.mpy", "old contents that are longer than nothing");

        Ok(Python.RunBox(root, BoxScripts.WriteFile("/lib/x.mpy", data, 1000)));

        Assert.Equal(data, File.ReadAllBytes(OnBox("lib/x.mpy")));
        Assert.Equal(["x.mpy"], Directory.GetFiles(OnBox("lib")).Select(Path.GetFileName));
    }

    [Fact]
    public void WriteFile_LogText_NamesPathAndByteRange_NotThePayload()
    {
        var commands = BoxScripts.WriteFile("lib/x.mpy", new byte[5000], 1536).ToList();

        Assert.Equal(
            [
                "write /lib/x.mpy bytes 0-1536 of 5000",
                "write /lib/x.mpy bytes 1536-3072 of 5000",
                "write /lib/x.mpy bytes 3072-4608 of 5000",
                "write /lib/x.mpy bytes 4608-5000 of 5000, then rename into place",
            ],
            commands.Select(c => c.LogText));
    }

    [Fact]
    public void WriteFile_Empty_OneCommand()
    {
        var c = Assert.Single(BoxScripts.WriteFile("config/empty.py", ReadOnlyMemory<byte>.Empty));
        Assert.Contains("\"wb\"", c.Code);
        Assert.Contains("os.rename(", c.Code);
        Assert.Equal("write /config/empty.py bytes 0-0 of 0, then rename into place", c.LogText);
    }

    [Fact]
    public void OtherCommands_HaveNoLogText() =>
        Assert.Null(BoxScripts.ReadBox().LogText);

    [Fact]
    public void WriteFile_Empty_OnTheBox_WritesEmptyFile()
    {
        Python.SkipIfMissing();
        Directory.CreateDirectory(OnBox("config"));

        Ok(Python.RunBox(root, BoxScripts.WriteFile("config/empty.py", ReadOnlyMemory<byte>.Empty)));

        Assert.Empty(File.ReadAllBytes(OnBox("config/empty.py")));
    }

    [Fact]
    public void WriteFile_ChunkSizeNotPositive_Throws() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => BoxScripts.WriteFile("a.py", new byte[3], 0).ToList());

    [Fact]
    public void WriteFile_PathWithQuoteAndUnicode_IsALiteral()
    {
        Python.SkipIfMissing();

        Ok(Python.RunBox(root, BoxScripts.WriteFile("it's café.py", "ok"u8.ToArray())));

        Assert.Equal("ok", File.ReadAllText(OnBox("it's café.py")));
    }

    [Fact]
    public void Remove_DeletesFile_MissingIsFine()
    {
        Python.SkipIfMissing();
        Put("lib/old.mpy", "x");

        Ok(Python.RunBox(root, BoxScripts.Remove("lib/old.mpy"), BoxScripts.Remove("lib/old.mpy"), BoxScripts.Remove("gone/never.py")));

        Assert.False(File.Exists(OnBox("lib/old.mpy")));
    }

    [Fact]
    public void Remove_OtherErrors_StillRaise()
    {
        Python.SkipIfMissing();
        Directory.CreateDirectory(OnBox("lib/dir"));
        File.WriteAllText(OnBox("lib/dir/f"), "x");

        Assert.NotEqual(0, Python.RunBox(root, BoxScripts.Remove("lib/dir")).ExitCode);
    }

    [Fact]
    public void SetDevFlag_OnCreatesFlag_OffRemovesIt_BothRepeatable()
    {
        Python.SkipIfMissing();

        Ok(Python.RunBox(root, BoxScripts.SetDevFlag(true), BoxScripts.SetDevFlag(true)));
        Assert.True(File.Exists(OnBox("config/dev_mode")));

        Ok(Python.RunBox(root, BoxScripts.SetDevFlag(false), BoxScripts.SetDevFlag(false)));
        Assert.False(File.Exists(OnBox("config/dev_mode")));
    }

    // ---- firmware calls

    [Fact]
    public void ClearState_CallsRecovery()
    {
        Python.SkipIfMissing();
        Assert.Equal(["cleared"], Ok(Python.RunBox(root, BoxScripts.ClearState())).Marked);
    }

    [Fact]
    public void Mac_PrintsMarkedWifiMac()
    {
        Python.SkipIfMissing();
        Assert.Equal(["80b54eea38b0"], Ok(Python.RunBox(root, BoxScripts.Mac())).Marked);
    }

    [Fact]
    public void Mac_NeedsNoAppModules()
    {
        // A box with only MicroPython on it (no app, no config/settings.py) must still give its MAC.
        Assert.DoesNotContain("core", BoxScripts.Mac().Code, StringComparison.Ordinal);
        Assert.DoesNotContain("recovery", BoxScripts.Mac().Code, StringComparison.Ordinal);
    }

    [Fact]
    public void WriteWifi_Psk_UsesLiteralsAndListsSecret()
    {
        var c = BoxScripts.WriteWifi(new("ExampleNet", WifiSecurity.Wpa2Personal, "p\"w", null, null, null, null));
        Assert.Contains("c.set_wpa2_psk(\"ExampleNet\", \"p\\\"w\", None)", c.Code);
        Assert.Equal(["p\"w"], c.Secrets);
    }

    public static TheoryData<WifiSettings, string> WifiCases => new()
    {
        { Wifi(WifiSecurity.Wpa2Personal), "[[\"set_wpa2_psk\",\"ExampleNet\",\"p\\\"w\",null]]|null" },
        { Wifi(WifiSecurity.Wpa3Personal, bssid: "aa:bb:cc:dd:ee:ff"),
          "[[\"set_wpa3_psk\",\"ExampleNet\",\"p\\\"w\",\"aa:bb:cc:dd:ee:ff\"]]|\"aa:bb:cc:dd:ee:ff\"" },
        { Wifi(WifiSecurity.Peap, username: "jdoe", identity: "anon@example.edu"),
          "[[\"set_eap_peap\",\"ExampleNet\",\"jdoe\",\"p\\\"w\",\"anon@example.edu\",\"ca-cert.pem\"]]|null" },
        { Wifi(WifiSecurity.Ttls, username: "jdoe", bssid: "aa:bb:cc:dd:ee:ff"),
          "[[\"set_eap_ttls\",\"ExampleNet\",\"jdoe\",\"p\\\"w\",\"jdoe\",\"ca-cert.pem\"]]|\"aa:bb:cc:dd:ee:ff\"" },
    };

    [Theory]
    [MemberData(nameof(WifiCases))]
    public void WriteWifi_OnTheBox_CallsTheMatchingSetter(WifiSettings wifi, string expected)
    {
        Python.SkipIfMissing();

        var saved = Json(Ok(Python.RunBox(root, BoxScripts.WriteWifi(wifi))));

        Assert.Equal(expected, $"{saved.GetProperty("calls").GetRawText().Replace(" ", "", StringComparison.Ordinal)}|{saved.GetProperty("bssid").GetRawText()}");
    }

    [Fact]
    public void WriteWifi_Peap_IdentityDefaultsToUsername_AndCaPath()
    {
        var c = BoxScripts.WriteWifi(Wifi(WifiSecurity.Peap, username: "jdoe"));
        Assert.Contains("c.set_eap_peap(\"ExampleNet\", \"jdoe\", \"p\\\"w\", \"jdoe\", \"ca-cert.pem\")", c.Code);
        Assert.Equal(["p\"w"], c.Secrets);
    }

    [Theory]
    [InlineData(WifiSecurity.Peap), InlineData(WifiSecurity.Ttls)]
    public void WriteWifi_EnterpriseWithoutUsername_SaysFixTheSite(WifiSecurity security)
    {
        var e = Assert.Throws<ImagerException>(() => BoxScripts.WriteWifi(Wifi(security)));

        Assert.Equal($"The location's WiFi uses {security} but has no username.", e.Message);
        Assert.Equal("Add the username in the location's WiFi tab.", e.NextAction);
    }

    [Theory]
    [InlineData(WifiSecurity.Peap), InlineData(WifiSecurity.Ttls)]
    public void WriteWifi_EnterpriseWithBlankUsername_SaysFixTheSite(WifiSecurity security) =>
        Assert.Throws<ImagerException>(() => BoxScripts.WriteWifi(Wifi(security, username: "  ")));

    [Fact]
    public void WriteWifi_SaveFails_Raises()
    {
        Python.SkipIfMissing();
        var run = Python.RunBox(root, BoxScripts.WriteWifi(Wifi(WifiSecurity.Wpa2Personal, ssid: "save-fails")));
        Assert.NotEqual(0, run.ExitCode);
        Assert.Contains("wifi save failed", run.Stderr);
    }

    [Fact]
    public void WriteWifi_UnicodeAndEscapes_ArriveIntact()
    {
        Python.SkipIfMissing();
        var wifi = new WifiSettings("Café \"Net\"\\", WifiSecurity.Wpa2Personal, "pä\ns\x01😀", null, null, null, null);

        var call = Json(Ok(Python.RunBox(root, BoxScripts.WriteWifi(wifi)))).GetProperty("calls")[0];

        Assert.Equal("Café \"Net\"\\", call[1].GetString());
        Assert.Equal("pä\ns\x01😀", call[2].GetString());
    }

    [Fact]
    public void WriteOta_SplitsRepository_ListsToken()
    {
        var c = BoxScripts.WriteOta(new(true, "ACherniske/portalbox-firmware", "ghp_x\"y", ["config/extra.py"]));
        Assert.Contains("from net import ota", c.Code);
        Assert.Contains(
            "ota.create_config(user=\"ACherniske\", repository=\"portalbox-firmware\", token=\"ghp_x\\\"y\", ignore=[\"config/extra.py\"], enabled=True)",
            c.Code);
        Assert.Equal(["ghp_x\"y"], c.Secrets);
    }

    [Fact]
    public void WriteOta_OnTheBox_PassesEveryField()
    {
        Python.SkipIfMissing();
        var c = BoxScripts.WriteOta(new(false, "owner/name", "", ["a", "b"]));

        var cfg = Json(Ok(Python.RunBox(root, c)));

        Assert.Equal("owner", cfg.GetProperty("user").GetString());
        Assert.Equal("name", cfg.GetProperty("repository").GetString());
        Assert.Equal("", cfg.GetProperty("token").GetString());
        Assert.Equal(["a", "b"], cfg.GetProperty("ignore").EnumerateArray().Select(e => e.GetString()));
        Assert.False(cfg.GetProperty("enabled").GetBoolean());
        Assert.Empty(c.Secrets);
    }

    [Theory]
    [InlineData("noslash"), InlineData("a/b/c"), InlineData("/name"), InlineData("owner/"), InlineData("")]
    [InlineData("own er/name"), InlineData("owner/na\"me")]
    public void WriteOta_RepositoryNotOwnerSlashName_SaysFixTheSite(string repository)
    {
        var e = Assert.Throws<ImagerException>(() => BoxScripts.WriteOta(new(true, repository, "ghp_example", [])));

        Assert.Equal($"The location's update repository \"{repository}\" is not owner/name.", e.Message);
        Assert.Equal("Fix the repository in the location's Updates tab.", e.NextAction);
    }

    [Theory]
    [InlineData(" owner/name"), InlineData("owner/name "), InlineData("\towner/name\n")]
    public void WriteOta_SurroundingSpaces_Trimmed(string repository) =>
        Assert.Contains(
            "user=\"owner\", repository=\"name\",",
            BoxScripts.WriteOta(new(true, repository, "", [])).Code);
}
