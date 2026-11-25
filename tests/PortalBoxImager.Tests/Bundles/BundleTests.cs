using System.Text;
using PortalBoxImager.Core;
using PortalBoxImager.Core.Bundles;

namespace PortalBoxImager.Tests.Bundles;

public class BundleTests
{
    static byte[] Fixture() =>
        File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "v0.2.0", "portalbox.bundle"));

    static int HeaderEnd(byte[] data) => Array.IndexOf(data, (byte)'\n');

    [Fact]
    public void Sha_MatchesGit() =>
        Assert.Equal("ce013625030ba8dba906f756967f9e9ca394464a", GitBlob.Sha("hello\n"u8)); // git hash-object

    [Fact]
    public void Sha_Empty_MatchesGit() =>
        Assert.Equal("e69de29bb2d1d6434b8b29ae775ad8c2e48c5391", GitBlob.Sha([]));

    [Fact]
    public void Read_RealRelease_HasAnchorsAndMpy()
    {
        var b = Bundle.Read(Fixture());
        Assert.Equal((1, "6.3", "v0.2.0"), (b.Format, b.Mpy, b.Version));
        Assert.Contains(b.Files, f => f.Path == "recovery.py");
        Assert.Contains(b.Files, f => f.Path == "core/main.mpy");
        Assert.DoesNotContain(b.Files, f => f.Path.StartsWith("config/"));
        Assert.All(b.Files, f => Assert.Equal(f.Sha, GitBlob.Sha(b.Content(f.Path).Span)));
        Assert.All(b.Files, f => Assert.Equal(f.Size, b.Content(f.Path).Length));
    }

    [Fact]
    public void Read_KeepsTheBytesItWasReadFrom()
    {
        var data = Fixture();

        Assert.Equal(data, Bundle.Read(data).Data.ToArray());
    }

    [Fact]
    public void Read_RealRelease_HashesMatchFiles()
    {
        var b = Bundle.Read(Fixture());
        Assert.Equal(b.Files.Count, b.Hashes.Count);
        Assert.All(b.Files, f => Assert.Equal(f.Sha, b.Hashes[f.Path]));
    }

    [Fact]
    public void Read_FlippedByte_Refused()
    {
        var data = Fixture();
        data[HeaderEnd(data) + 1 + 100] ^= 0x01;
        Assert.Throws<BundleException>(() => Bundle.Read(data));
    }

    [Fact]
    public void Read_Truncated_Refused()
    {
        var data = Fixture();
        Assert.Throws<BundleException>(() => Bundle.Read(data.AsMemory(0, data.Length - 1)));
    }

    [Fact]
    public void Read_ExtraBytes_Refused()
    {
        var data = Fixture().Append((byte)0).ToArray();
        Assert.Throws<BundleException>(() => Bundle.Read(data));
    }

    [Fact]
    public void Read_Format2_Refused()
    {
        var data = Fixture();
        var header = Encoding.UTF8.GetString(data, 0, HeaderEnd(data));
        Assert.StartsWith("{\"format\":1,", header);
        data[HeaderEnd(data) - header.Length + "{\"format\":".Length] = (byte)'2';
        Assert.Throws<BundleException>(() => Bundle.Read(data));
    }

    [Fact]
    public void Read_NoNewline_Refused()
    {
        var data = Fixture();
        Assert.Throws<BundleException>(() => Bundle.Read(data.AsMemory(0, HeaderEnd(data))));
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("{\"format\":1,\"mpy\":\"6.3\",\"version\":\"v1\"}")]
    [InlineData("{\"format\":1,\"mpy\":\"6.3\",\"version\":\"v1\",\"files\":[[\"a\",-1,\"x\"]]}")]
    [InlineData("{\"format\":1,\"mpy\":\"6.3\",\"version\":\"v1\",\"files\":[[\"a\",1]]}")]
    public void Read_BadHeader_Refused(string header) =>
        Assert.Throws<BundleException>(() => Bundle.Read(Encoding.UTF8.GetBytes(header + "\nx")));

    [Fact]
    public void Read_DuplicatePath_Refused()
    {
        var sha = GitBlob.Sha("x"u8);
        var header = $"{{\"format\":1,\"mpy\":\"6.3\",\"version\":\"v1\",\"files\":[[\"a\",1,\"{sha}\"],[\"a\",1,\"{sha}\"]]}}";
        Assert.Throws<BundleException>(() => Bundle.Read(Encoding.UTF8.GetBytes(header + "\nxx")));
    }

    private static byte[] OneFile(string path)
    {
        var sha = GitBlob.Sha("x"u8);
        var header = $"{{\"format\":1,\"mpy\":\"6.3\",\"version\":\"v1\",\"files\":[[{System.Text.Json.JsonSerializer.Serialize(path)},1,\"{sha}\"]]}}";
        return Encoding.UTF8.GetBytes(header + "\nx");
    }

    [Theory]
    [InlineData("")]
    [InlineData("/core/x.mpy")]
    [InlineData("core//x.mpy")]
    [InlineData("core/x.mpy/")]
    [InlineData("../boot.py")]
    [InlineData("core/../../x.py")]
    [InlineData("./main.py")]
    [InlineData("core\\x.mpy")]
    [InlineData("config/settings.py")]
    [InlineData("config")]
    [InlineData("ca-cert.pem")]
    public void Read_UnsafePath_Refused(string path)
    {
        var e = Assert.Throws<BundleException>(() => Bundle.Read(OneFile(path)));
        Assert.Contains("path", e.Detail);
    }

    [Theory]
    [InlineData("main.py")]
    [InlineData("core/x.mpy")]
    [InlineData("configs/x.py")]
    [InlineData("lib/config/x.py")]
    [InlineData(".hidden")]
    [InlineData("a..b.py")]
    public void Read_OrdinaryPath_Accepted(string path) =>
        Assert.Equal(path, Bundle.Read(OneFile(path)).Files.Single().Path);

    [Fact]
    public void BundleException_IsImagerException_WithNextAction()
    {
        var e = Assert.Throws<BundleException>(() => Bundle.Read("x"u8.ToArray()));
        ImagerException ie = e;
        Assert.Equal("The downloaded app bundle is damaged or from a newer tool.", ie.Message);
        Assert.Equal("Try again; if it keeps failing, update Portal Box Imager.", ie.NextAction);
    }
}
