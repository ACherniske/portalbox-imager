using System.Text;
using System.Text.Json.Nodes;
using PortalBoxImager.Core;
using PortalBoxImager.Core.Profiles;
using PortalBoxImager.Core.Settings;

namespace PortalBoxImager.Tests.Profiles;

public sealed class HardwareTests : IDisposable
{
    private readonly string dir = Directory.CreateTempSubdirectory("pbi-hw-").FullName;
    private readonly AppPaths paths;
    private readonly HardwareStore store;

    public HardwareTests()
    {
        paths = new AppPaths(Path.Combine(dir, "roaming"), Path.Combine(dir, "local"));
        store = new HardwareStore(paths);
    }

    public void Dispose() => Directory.Delete(dir, recursive: true);

    private string FileOf(string id) => Path.Combine(paths.Hardware, id + ".json");

    private static void AssertDamaged(Action read)
    {
        var e = Assert.Throws<ImagerException>(read);
        Assert.Equal("This hardware file is damaged or from a newer tool.", e.Message);
        Assert.Equal("Ask for a fresh export.", e.NextAction);
    }

    private static byte[] Json(string text) => Encoding.UTF8.GetBytes(text);

    [Fact]
    public void Hardware_Export_RoundTrip_IntsAndStrings()
    {
        var read = HardwareExport.Read(HardwareExport.Write(Samples.Hardware));

        Assert.NotEqual(Samples.Hardware.Id, read.Id);
        Assert.Matches("^[0-9a-f]{32}$", read.Id);
        ProfileAssert.Equal(Samples.Hardware with { Id = read.Id }, read);
    }

    [Fact]
    public void Hardware_Export_Shape()
    {
        var o = JsonNode.Parse(HardwareExport.Write(Samples.Hardware))!.AsObject();

        Assert.Equal(["format", "name", "pins", "settings"], o.Select(p => p.Key));
        Assert.Equal(1, (int)o["format"]!);
        Assert.Equal("Rev C board", (string)o["name"]!);
        Assert.Equal(5, (long)o["pins"]!["PIN_RELAY"]!);
        Assert.Equal(long.MaxValue, (long)o["pins"]!["BIG"]!);
        Assert.Equal("st7789 \"wide\"\n", (string)o["settings"]!["DISPLAY"]!);
        Assert.Equal(250, (long)o["settings"]!["TIMEOUT_MS"]!);
    }

    [Fact]
    public void Hardware_Export_Empty_RoundTrips()
    {
        var empty = new HardwareProfile("x", "Empty", new Dictionary<string, SettingValue>(), new Dictionary<string, SettingValue>());

        var read = HardwareExport.Read(HardwareExport.Write(empty));

        ProfileAssert.Equal(empty with { Id = read.Id }, read);
    }

    [Fact]
    public void Hardware_Export_Format2_Throws()
    {
        AssertDamaged(() => HardwareExport.Read(Json("""{"format":2,"name":"n","pins":{},"settings":{}}""")));
    }

    [Theory]
    [InlineData("")]
    [InlineData("{")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("""{"name":"n","pins":{},"settings":{}}""")]
    [InlineData("""{"format":0,"name":"n","pins":{},"settings":{}}""")]
    [InlineData("""{"format":"1","name":"n","pins":{},"settings":{}}""")]
    [InlineData("""{"format":1,"pins":{},"settings":{}}""")]
    [InlineData("""{"format":1,"name":5,"pins":{},"settings":{}}""")]
    [InlineData("""{"format":1,"name":"n","settings":{}}""")]
    [InlineData("""{"format":1,"name":"n","pins":{}}""")]
    [InlineData("""{"format":1,"name":"n","pins":[],"settings":{}}""")]
    [InlineData("""{"format":1,"name":"n","pins":{"A":1.5},"settings":{}}""")]
    [InlineData("""{"format":1,"name":"n","pins":{"A":1e3},"settings":{}}""")]
    [InlineData("""{"format":1,"name":"n","pins":{"A":true},"settings":{}}""")]
    [InlineData("""{"format":1,"name":"n","pins":{"A":null},"settings":{}}""")]
    [InlineData("""{"format":1,"name":"n","pins":{"A":[1]},"settings":{}}""")]
    [InlineData("""{"format":1,"name":"n","pins":{"A":9223372036854775808},"settings":{}}""")]
    [InlineData("""{"format":1,"name":"n","pins":{},"settings":{"B":{}}}""")]
    public void Hardware_Export_Damaged_Throws(string json)
    {
        AssertDamaged(() => HardwareExport.Read(Json(json)));
    }

    [Fact]
    public void Hardware_Export_NegativeAndMinValues_Read()
    {
        var read = HardwareExport.Read(Json("""{"format":1,"name":"n","pins":{"A":-9223372036854775808,"B":-1},"settings":{"C":""}}"""));

        Assert.Equal(new SettingValue.Int(long.MinValue), read.Pins["A"]);
        Assert.Equal(new SettingValue.Int(-1), read.Pins["B"]);
        Assert.Equal(new SettingValue.Str(""), read.Settings["C"]);
    }

    [Fact]
    public void Hardware_Store_RoundTrip_KeepsId()
    {
        store.Save(Samples.Hardware);

        ProfileAssert.Equal(Samples.Hardware, store.List().Single());
    }

    [Fact]
    public void Hardware_Store_OnDiskShape()
    {
        store.Save(Samples.Hardware);

        var o = JsonNode.Parse(File.ReadAllText(FileOf(Samples.Hardware.Id)))!.AsObject();
        Assert.Equal(["format", "id", "name", "pins", "settings"], o.Select(p => p.Key));
        Assert.Equal("hw-1", (string)o["id"]!);
    }

    [Fact]
    public void Hardware_Store_ListSorted_DeleteAndNoTmp()
    {
        Assert.Empty(store.List());
        store.Save(Samples.Hardware with { Id = "a", Name = "zeta" });
        store.Save(Samples.Hardware with { Id = "b", Name = "Alpha" });
        store.Save(Samples.Hardware with { Id = "b", Name = "beta" });
        File.WriteAllText(Path.Combine(paths.Hardware, "c.json.tmp"), "{");

        Assert.Equal(["beta", "zeta"], store.List().Select(h => h.Name));

        store.Delete("a");
        store.Delete("missing");
        Assert.Equal("b", store.List().Single().Id);
        Assert.Equal(["b.json", "c.json.tmp"], Directory.GetFiles(paths.Hardware).Select(Path.GetFileName).Order(StringComparer.Ordinal));
    }

    [Theory]
    [InlineData("")]
    [InlineData("..")]
    [InlineData("..\\evil")]
    [InlineData("a/b")]
    public void Hardware_Store_BadId_Throws(string id)
    {
        Assert.Throws<ArgumentException>(() => store.Save(Samples.Hardware with { Id = id }));
        Assert.Throws<ArgumentException>(() => store.Delete(id));
    }

    [Theory]
    [InlineData("{")]
    [InlineData("""{"format":2,"id":"broken","name":"n","pins":{},"settings":{}}""")]
    [InlineData("""{"format":1,"name":"n","pins":{},"settings":{}}""")]
    [InlineData("""{"format":1,"id":"broken","name":"n","pins":{"A":1.5},"settings":{}}""")]
    public void Hardware_Store_DamagedFile_ThrowsNamingFile(string json)
    {
        Directory.CreateDirectory(paths.Hardware);
        File.WriteAllText(FileOf("broken"), json);

        var e = Assert.Throws<ImagerException>(() => store.List());
        Assert.Contains("broken.json", e.Message + e.NextAction);
    }

    [Fact]
    public void Hardware_Store_CopyBesideOriginal_ThrowsNamingTheCopy()
    {
        store.Save(Samples.Hardware);
        File.Copy(FileOf(Samples.Hardware.Id), FileOf("hw-1 - Copy"));

        var e = Assert.Throws<ImagerException>(() => store.List());
        Assert.Contains("hw-1 - Copy.json", e.Message);
    }
}
