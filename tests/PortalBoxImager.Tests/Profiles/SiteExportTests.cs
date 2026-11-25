using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using PortalBoxImager.Core;
using PortalBoxImager.Core.Profiles;

namespace PortalBoxImager.Tests.Profiles;

public class SiteExportTests
{
    private const string Pass = "correct horse battery staple";

    // One export shared by the read-only tests: PBKDF2 at 600000 iterations is deliberately slow.
    private static readonly byte[] Exported = SiteExport.Write(Samples.Enterprise, Pass);

    private static JsonObject Envelope(byte[] file) => JsonNode.Parse(file)!.AsObject();

    private static byte[] Bytes(JsonObject o) => Encoding.UTF8.GetBytes(o.ToJsonString());

    private static byte[] Edit(byte[] file, Action<JsonObject> change)
    {
        var o = Envelope(file);
        change(o);
        return Bytes(o);
    }

    private static byte[] FlipByte(string base64, int index = 0)
    {
        var b = Convert.FromBase64String(base64);
        b[index] ^= 0x01;
        return b;
    }

    /// <summary>Opens an export independently of SiteExport, to check what is inside.</summary>
    private static JsonObject Open(byte[] file, string passphrase)
    {
        var o = Envelope(file);
        var key = Rfc2898DeriveBytes.Pbkdf2(
            Encoding.UTF8.GetBytes(passphrase), Convert.FromBase64String((string)o["salt"]!), 600000, HashAlgorithmName.SHA256, 32);
        var cipher = Convert.FromBase64String((string)o["ciphertext"]!);
        var plain = new byte[cipher.Length];
        using var gcm = new AesGcm(key, 16);
        gcm.Decrypt(Convert.FromBase64String((string)o["nonce"]!), cipher, Convert.FromBase64String((string)o["tag"]!), plain);
        return JsonNode.Parse(plain)!.AsObject();
    }

    /// <summary>Seals arbitrary inner JSON the way SiteExport does, to feed Read bad content under a good tag.</summary>
    private static byte[] Seal(string innerJson, string passphrase)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        var nonce = RandomNumberGenerator.GetBytes(12);
        var key = Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(passphrase), salt, 600000, HashAlgorithmName.SHA256, 32);
        var plain = Encoding.UTF8.GetBytes(innerJson);
        var cipher = new byte[plain.Length];
        var tag = new byte[16];
        using var gcm = new AesGcm(key, 16);
        gcm.Encrypt(nonce, plain, cipher, tag);
        return Bytes(new JsonObject
        {
            ["format"] = 1,
            ["kdf"] = "PBKDF2-SHA256",
            ["iterations"] = 600000,
            ["salt"] = Convert.ToBase64String(salt),
            ["nonce"] = Convert.ToBase64String(nonce),
            ["ciphertext"] = Convert.ToBase64String(cipher),
            ["tag"] = Convert.ToBase64String(tag),
        });
    }

    private static void AssertWrongPassphrase(Action read)
    {
        var e = Assert.Throws<WrongPassphraseException>(read);
        Assert.IsAssignableFrom<ImagerException>(e);
        Assert.Equal("Wrong passphrase or damaged file.", e.Message);
        Assert.Equal("Check the passphrase with whoever exported the file.", e.NextAction);
    }

    [Fact]
    public void Export_RoundTrip_NewId()
    {
        var read = SiteExport.Read(Exported, Pass);

        Assert.NotEqual(Samples.Enterprise.Id, read.Id);
        Assert.Matches("^[0-9a-f]{32}$", read.Id);
        ProfileAssert.Equal(Samples.Enterprise with { Id = read.Id }, read);
    }

    [Fact]
    public void Export_RoundTrip_PersonalWithIgnoreList_UnicodePassphrase()
    {
        var file = SiteExport.Write(Samples.Personal, "pässwörd 🔑");

        var read = SiteExport.Read(file, "pässwörd 🔑");

        ProfileAssert.Equal(Samples.Personal with { Id = read.Id }, read);
    }

    [Fact]
    public void Export_EachReadGetsItsOwnId()
    {
        Assert.NotEqual(SiteExport.Read(Exported, Pass).Id, SiteExport.Read(Exported, Pass).Id);
    }

    [Fact]
    public void Export_WrongPassphrase_Throws()
    {
        AssertWrongPassphrase(() => SiteExport.Read(Exported, Pass + "!"));
    }

    [Fact]
    public void Export_TamperedCiphertext_Throws()
    {
        var file = Edit(Exported, o => o["ciphertext"] = Convert.ToBase64String(FlipByte((string)o["ciphertext"]!, 7)));

        AssertWrongPassphrase(() => SiteExport.Read(file, Pass));
    }

    [Theory]
    [InlineData("tag")]
    [InlineData("nonce")]
    [InlineData("salt")]
    public void Export_TamperedHeaderField_Throws(string field)
    {
        var file = Edit(Exported, o => o[field] = Convert.ToBase64String(FlipByte((string)o[field]!)));

        AssertWrongPassphrase(() => SiteExport.Read(file, Pass));
    }

    public static TheoryData<string, JsonNode?> BadEnvelopeFields => new()
    {
        { "format", 2 },
        { "format", "1" },
        { "kdf", "PBKDF2-SHA1" },
        { "iterations", 1 },
        { "iterations", 0 },
        { "iterations", -1 },
        { "iterations", 600001 },
        { "salt", "not base64!" },
        { "salt", null },
        { "tag", "" },
        { "nonce", Convert.ToBase64String(new byte[16]) },
        { "salt", Convert.ToBase64String(new byte[8]) },
    };

    [Theory]
    [MemberData(nameof(BadEnvelopeFields))]
    public void Export_BadEnvelopeField_Throws(string field, JsonNode? value)
    {
        var file = Edit(Exported, o => o[field] = value);

        AssertWrongPassphrase(() => SiteExport.Read(file, Pass));
    }

    [Theory]
    [InlineData("format")]
    [InlineData("kdf")]
    [InlineData("iterations")]
    [InlineData("salt")]
    [InlineData("nonce")]
    [InlineData("ciphertext")]
    [InlineData("tag")]
    public void Export_MissingEnvelopeField_Throws(string field)
    {
        var file = Edit(Exported, o => o.Remove(field));

        AssertWrongPassphrase(() => SiteExport.Read(file, Pass));
    }

    [Theory]
    [InlineData("")]
    [InlineData("{")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("\"x\"")]
    public void Export_NotAnEnvelope_Throws(string text)
    {
        AssertWrongPassphrase(() => SiteExport.Read(Encoding.UTF8.GetBytes(text), Pass));
    }

    [Fact]
    public void Export_Envelope_HasPinnedFields()
    {
        var o = Envelope(Exported);

        Assert.Equal(1, (int)o["format"]!);
        Assert.Equal("PBKDF2-SHA256", (string)o["kdf"]!);
        Assert.Equal(600000, (int)o["iterations"]!);
        Assert.Equal(16, Convert.FromBase64String((string)o["salt"]!).Length);
        Assert.Equal(12, Convert.FromBase64String((string)o["nonce"]!).Length);
        Assert.Equal(16, Convert.FromBase64String((string)o["tag"]!).Length);
        Assert.Equal(["format", "kdf", "iterations", "salt", "nonce", "ciphertext", "tag"], o.Select(p => p.Key));
        var text = Encoding.UTF8.GetString(Exported);
        Assert.DoesNotContain("ünï", text);
        Assert.DoesNotContain("ExampleNet", text);
        Assert.DoesNotContain("Campus Lab", text);
    }

    [Fact]
    public void Export_Plaintext_HoldsSecretsInClear_NoId()
    {
        var inner = Open(Exported, Pass);

        Assert.Equal(1, (int)inner["format"]!);
        Assert.False(inner.ContainsKey("id"));
        Assert.Equal("Campus Lab", (string)inner["name"]!);
        Assert.Equal("p\"w\\ünï", (string)inner["wifi"]!["password"]!);
        Assert.Equal("Ttls", (string)inner["wifi"]!["security"]!);
        Assert.Equal("", (string)inner["ota"]!["token"]!);
        Assert.False(inner["wifi"]!.AsObject().ContainsKey("passwordProtected"));
    }

    [Fact]
    public void Export_SaltAndNonceAreFresh()
    {
        var other = Envelope(SiteExport.Write(Samples.Enterprise, Pass));
        var first = Envelope(Exported);

        Assert.NotEqual((string)first["salt"]!, (string)other["salt"]!);
        Assert.NotEqual((string)first["nonce"]!, (string)other["nonce"]!);
    }

    [Fact]
    public void Export_EmptyPassphrase_Refused()
    {
        Assert.Throws<ArgumentException>(() => SiteExport.Write(Samples.Personal, ""));
    }

    [Theory]
    [InlineData("{")]
    [InlineData("null")]
    [InlineData("""{"format":2,"name":"n","serverUrl":"","wifi":{"ssid":"s","security":"Wpa2Personal","password":"p"},"ota":{"enabled":false,"repository":"o/r","token":"","ignore":[]}}""")]
    [InlineData("""{"format":1,"name":"n","serverUrl":"","wifi":{"ssid":"s","security":"Bogus","password":"p"},"ota":{"enabled":false,"repository":"o/r","token":"","ignore":[]}}""")]
    [InlineData("""{"format":1,"name":"n","serverUrl":"","wifi":{"ssid":"s","security":"Wpa2Personal"},"ota":{"enabled":false,"repository":"o/r","token":"","ignore":[]}}""")]
    [InlineData("""{"format":1,"name":"n","serverUrl":"","wifi":{"ssid":"s","security":"Wpa2Personal","password":"p"},"ota":{"enabled":false,"repository":"o/r","ignore":[]}}""")]
    [InlineData("""{"format":1,"name":"n","serverUrl":"","wifi":{"ssid":"s","security":"Wpa2Personal","passwordProtected":"p"},"ota":{"enabled":false,"repository":"o/r","token":"","ignore":[]}}""")]
    public void Export_BadContentUnderGoodTag_Throws(string inner)
    {
        AssertWrongPassphrase(() => SiteExport.Read(Seal(inner, Pass), Pass));
    }

    [Fact]
    public void Export_MinimalContentUnderGoodTag_Reads()
    {
        const string inner = """{"format":1,"name":"n","serverUrl":"","wifi":{"ssid":"s","security":"Wpa2Personal","password":"p"},"ota":{"enabled":false,"repository":"o/r","token":"t","ignore":["/a"]}}""";

        var site = SiteExport.Read(Seal(inner, Pass), Pass);

        ProfileAssert.Equal(
            new SiteProfile(site.Id, "n", "", new WifiSettings("s", WifiSecurity.Wpa2Personal, "p", null, null, null, null), new OtaSettings(false, "o/r", "t", ["/a"])),
            site);
    }
}
