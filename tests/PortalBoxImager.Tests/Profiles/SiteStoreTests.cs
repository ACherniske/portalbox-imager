using System.Text.Json.Nodes;
using PortalBoxImager.Core;
using PortalBoxImager.Core.Profiles;

namespace PortalBoxImager.Tests.Profiles;

public sealed class SiteStoreTests : IDisposable
{
    private readonly string dir = Directory.CreateTempSubdirectory("pbi-sites-").FullName;
    private readonly AppPaths paths;
    private readonly FakeProtector protector = new();
    private readonly SiteStore store;

    public SiteStoreTests()
    {
        paths = new AppPaths(Path.Combine(dir, "roaming"), Path.Combine(dir, "local"));
        store = new SiteStore(paths, protector);
    }

    public void Dispose() => Directory.Delete(dir, recursive: true);

    private string FileOf(string id) => Path.Combine(paths.Sites, id + ".json");

    private void WriteRaw(string id, string json)
    {
        Directory.CreateDirectory(paths.Sites);
        File.WriteAllText(FileOf(id), json);
    }

    [Fact]
    public void Store_RoundTrip_SecretsNotOnDiskInClear()
    {
        store.Save(Samples.Personal);

        var raw = File.ReadAllText(FileOf(Samples.Personal.Id));
        Assert.DoesNotContain("S3cret-pw", raw);
        Assert.DoesNotContain("ghp_example", raw);
        ProfileAssert.Equal(Samples.Personal, store.List().Single());
    }

    [Fact]
    public void Store_RoundTrip_EnterpriseAndEmptyToken()
    {
        store.Save(Samples.Enterprise);

        ProfileAssert.Equal(Samples.Enterprise, store.List().Single());
    }

    [Fact]
    public void Store_OnDiskShape()
    {
        store.Save(Samples.Personal);

        var o = JsonNode.Parse(File.ReadAllText(FileOf(Samples.Personal.Id)))!.AsObject();
        Assert.Equal(1, (int)o["format"]!);
        Assert.Equal(Samples.Personal.Id, (string)o["id"]!);
        Assert.Equal("Example Makerspace", (string)o["name"]!);
        Assert.Equal("https://portal.example.edu", (string)o["serverUrl"]!);
        var wifi = o["wifi"]!.AsObject();
        Assert.Equal("ExampleNet", (string)wifi["ssid"]!);
        Assert.Equal("Wpa2Personal", (string)wifi["security"]!);
        Assert.Equal(new FakeProtector().Protect("S3cret-pw"), (string)wifi["passwordProtected"]!);
        Assert.Null(wifi["username"]);
        Assert.True(wifi.ContainsKey("bssid"));
        Assert.False(wifi.ContainsKey("password"));
        var ota = o["ota"]!.AsObject();
        Assert.True((bool)ota["enabled"]!);
        Assert.Equal("ACherniske/portalbox-firmware", (string)ota["repository"]!);
        Assert.Equal(new FakeProtector().Protect("ghp_example"), (string)ota["tokenProtected"]!);
        Assert.Equal(["/config/keep.txt", "/data"], ota["ignore"]!.AsArray().Select(n => (string)n!));
        Assert.False(ota.ContainsKey("token"));
    }

    [Fact]
    public void Store_EmptySecret_StaysEmptyWithoutProtector()
    {
        var site = Samples.Personal with
        {
            Wifi = Samples.Personal.Wifi with { Password = "" },
            Ota = Samples.Personal.Ota with { Token = "" },
        };

        store.Save(site);
        var o = JsonNode.Parse(File.ReadAllText(FileOf(site.Id)))!.AsObject();
        var listed = store.List().Single();

        Assert.Equal("", (string)o["wifi"]!["passwordProtected"]!);
        Assert.Equal("", (string)o["ota"]!["tokenProtected"]!);
        Assert.Equal(0, protector.Calls);
        ProfileAssert.Equal(site, listed);
    }

    [Fact]
    public void Store_List_SortedByName()
    {
        store.Save(Samples.Personal with { Id = "a", Name = "zeta" });
        store.Save(Samples.Personal with { Id = "b", Name = "Alpha" });
        store.Save(Samples.Personal with { Id = "c", Name = "beta" });

        Assert.Equal(["Alpha", "beta", "zeta"], store.List().Select(s => s.Name));
    }

    [Fact]
    public void Store_List_NoDirectory_Empty()
    {
        Assert.Empty(store.List());
        Assert.False(Directory.Exists(paths.Sites));
    }

    [Fact]
    public void Store_Save_Overwrites_LeavesNoTmp()
    {
        store.Save(Samples.Personal);
        store.Save(Samples.Personal with { Name = "Renamed" });

        Assert.Equal("Renamed", store.List().Single().Name);
        Assert.Equal([Samples.Personal.Id + ".json"], Directory.GetFiles(paths.Sites).Select(Path.GetFileName));
    }

    [Fact]
    public void Store_List_IgnoresLeftoverTmp()
    {
        store.Save(Samples.Personal);
        File.WriteAllText(Path.Combine(paths.Sites, "crashed.json.tmp"), "{");

        Assert.Single(store.List());
    }

    [Fact]
    public void Store_Delete_RemovesOnlyThatSite()
    {
        store.Save(Samples.Personal);
        store.Save(Samples.Enterprise);

        store.Delete(Samples.Personal.Id);

        Assert.Equal(Samples.Enterprise.Id, store.List().Single().Id);
        Assert.False(File.Exists(FileOf(Samples.Personal.Id)));
    }

    [Fact]
    public void Store_Delete_Missing_IsNoOp()
    {
        store.Delete("nothing-here");
        Assert.Empty(store.List());
    }

    [Theory]
    [InlineData("")]
    [InlineData("..")]
    [InlineData("..\\evil")]
    [InlineData("a/b")]
    [InlineData("a.b")]
    [InlineData("C:")]
    [InlineData("x ")]
    public void Store_BadId_Throws(string id)
    {
        Assert.Throws<ArgumentException>(() => store.Save(Samples.Personal with { Id = id }));
        Assert.Throws<ArgumentException>(() => store.Delete(id));
    }

    [Fact]
    public void Store_LongId_Throws()
    {
        Assert.Throws<ArgumentException>(() => store.Save(Samples.Personal with { Id = new string('a', 65) }));
        store.Save(Samples.Personal with { Id = new string('a', 64) });
    }

    [Theory]
    [InlineData("other")]                                    // renamed by hand
    [InlineData("0f1e2d3c4b5a69788796a5b4c3d2e1f0 - Copy")] // Explorer copy
    [InlineData("0F1E2D3C4B5A69788796A5B4C3D2E1F0")]         // same id, other case
    public void Store_IdNotMatchingFileName_ThrowsNamingFile(string fileName)
    {
        store.Save(Samples.Personal);
        File.Copy(FileOf(Samples.Personal.Id), Path.Combine(paths.Sites, "staging.bin"));
        File.Delete(FileOf(Samples.Personal.Id));
        File.Move(Path.Combine(paths.Sites, "staging.bin"), Path.Combine(paths.Sites, fileName + ".json"));

        var e = Assert.Throws<ImagerException>(() => store.List());
        Assert.Contains(fileName + ".json", e.Message);
        Assert.Contains(Path.Combine(paths.Sites, fileName + ".json"), e.NextAction);
    }

    [Fact]
    public void Store_CopyBesideOriginal_ThrowsNamingTheCopy()
    {
        store.Save(Samples.Personal);
        File.Copy(FileOf(Samples.Personal.Id), FileOf("site - Copy"));

        var e = Assert.Throws<ImagerException>(() => store.List());
        Assert.Contains("site - Copy.json", e.Message);
    }

    [Fact]
    public void Store_HandEditedBadId_ThrowsNamingFile()
    {
        WriteRaw("a b", File.ReadAllText(SavedFile(Samples.Personal with { Id = "x" })).Replace("\"x\"", "\"a b\""));

        var e = Assert.Throws<ImagerException>(() => store.List());
        Assert.Contains("a b.json", e.Message);
    }

    private string SavedFile(SiteProfile site)
    {
        var scratch = new SiteStore(new AppPaths(Path.Combine(dir, "scratch"), Path.Combine(dir, "scratch-local")), protector);
        scratch.Save(site);
        return Path.Combine(dir, "scratch", "sites", site.Id + ".json");
    }

    [Theory]
    [InlineData("{")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("""{"format":2,"id":"broken","name":"n","serverUrl":"","wifi":{},"ota":{}}""")]
    public void Store_DamagedFile_ThrowsNamingFile(string json)
    {
        WriteRaw("broken", json);

        var e = Assert.Throws<ImagerException>(() => store.List());
        Assert.Contains("broken.json", e.Message + e.NextAction);
    }

    private sealed class OtherAccountProtector : ISecretProtector
    {
        public string Protect(string plain) => "blob";

        public string Unprotect(string protectedBase64) => throw new System.Security.Cryptography.CryptographicException("Key not valid for use in specified state.");
    }

    [Fact]
    public void Store_SecretFromOtherAccount_ThrowsNamingFile()
    {
        var other = new SiteStore(paths, new OtherAccountProtector());
        other.Save(Samples.Personal);

        var e = Assert.Throws<ImagerException>(() => other.List());
        Assert.Contains(Samples.Personal.Id + ".json", e.Message);
    }

    public static TheoryData<string, JsonNode?> BadFields => new()
    {
        { "format", 0 },
        { "security", "1" },
        { "security", "wpa2personal" },
        { "security", 0 },
        { "ssid", null },
        { "ssid", 5 },
        { "passwordProtected", "not-a-blob" },
        { "username", 5 },
        { "enabled", "true" },
        { "ignore", "x" },
        { "ignore", new JsonArray(1) },
        { "ignore", new JsonArray((JsonNode?)null) },
        { "format", "1" },
        { "format", 1.5 },
        { "serverUrl", null },
    };

    [Theory]
    [MemberData(nameof(BadFields))]
    public void Store_BadField_Throws(string field, JsonNode? value)
    {
        store.Save(Samples.Personal);
        var o = JsonNode.Parse(File.ReadAllText(FileOf(Samples.Personal.Id)))!.AsObject();
        var owner = o.ContainsKey(field) ? o : o["wifi"]!.AsObject().ContainsKey(field) ? o["wifi"]!.AsObject() : o["ota"]!.AsObject();
        owner[field] = value;
        File.WriteAllText(FileOf(Samples.Personal.Id), o.ToJsonString());

        Assert.Throws<ImagerException>(() => store.List());
    }

    [Theory]
    [InlineData("username")]
    [InlineData("identity")]
    [InlineData("caCertPem")]
    [InlineData("bssid")]
    public void Store_MissingOptionalField_IsNull(string field)
    {
        store.Save(Samples.Enterprise);
        var o = JsonNode.Parse(File.ReadAllText(FileOf(Samples.Enterprise.Id)))!.AsObject();
        o["wifi"]!.AsObject().Remove(field);
        File.WriteAllText(FileOf(Samples.Enterprise.Id), o.ToJsonString());

        var wifi = store.List().Single().Wifi;
        Assert.Null(field switch
        {
            "username" => wifi.Username,
            "identity" => wifi.Identity,
            "caCertPem" => wifi.CaCertPem,
            _ => wifi.Bssid,
        });
    }

    [Theory]
    [InlineData("ssid")]
    [InlineData("passwordProtected")]
    [InlineData("tokenProtected")]
    [InlineData("name")]
    [InlineData("id")]
    public void Store_MissingRequiredField_Throws(string field)
    {
        store.Save(Samples.Personal);
        var o = JsonNode.Parse(File.ReadAllText(FileOf(Samples.Personal.Id)))!.AsObject();
        var owner = o.ContainsKey(field) ? o : o["wifi"]!.AsObject().ContainsKey(field) ? o["wifi"]!.AsObject() : o["ota"]!.AsObject();
        owner.Remove(field);
        File.WriteAllText(FileOf(Samples.Personal.Id), o.ToJsonString());

        Assert.Throws<ImagerException>(() => store.List());
    }

    [Fact]
    public void Store_EveryWifiSecurity_RoundTrips()
    {
        foreach (var security in Enum.GetValues<WifiSecurity>())
        {
            var site = Samples.Enterprise with { Wifi = Samples.Enterprise.Wifi with { Security = security } };
            store.Save(site);
            Assert.Equal(security, store.List().Single().Wifi.Security);
        }
    }
}
