using System.Security.Cryptography;
using System.Text;
using PortalBoxImager.Core.Profiles;

namespace PortalBoxImager.Tests.Profiles;

public class DpapiProtectorTests
{
    private readonly DpapiProtector dpapi = new();

    [Theory]
    [InlineData("S3cret-pw")]
    [InlineData("p\"w\\ünï 🔑")]
    [InlineData("")]
    public void Dpapi_RoundTrip(string plain)
    {
        var blob = dpapi.Protect(plain);

        Assert.NotEqual(plain, blob);
        Assert.Equal(plain, dpapi.Unprotect(blob));
    }

    [Fact]
    public void Dpapi_IsCurrentUserWithPinnedEntropy()
    {
        var blob = Convert.FromBase64String(dpapi.Protect("S3cret-pw"));

        var plain = ProtectedData.Unprotect(blob, Encoding.UTF8.GetBytes("PortalBoxImager.v1"), DataProtectionScope.CurrentUser);
        Assert.Equal("S3cret-pw", Encoding.UTF8.GetString(plain));
        Assert.ThrowsAny<CryptographicException>(() => ProtectedData.Unprotect(blob, null, DataProtectionScope.CurrentUser));
    }

    [Fact]
    public void Dpapi_BlobIsNotMachineScope()
    {
        // Unprotect ignores the scope it is given, so read the blob's own flags. DPAPI blob layout:
        // version (4), provider GUID (16), master key version (4), master key GUID (16), flags (4).
        const uint CryptprotectLocalMachine = 0x4;
        var blob = Convert.FromBase64String(dpapi.Protect("S3cret-pw"));
        var machine = ProtectedData.Protect([1], null, DataProtectionScope.LocalMachine);

        Assert.NotEqual(0u, BitConverter.ToUInt32(machine, 40) & CryptprotectLocalMachine);
        Assert.Equal(0u, BitConverter.ToUInt32(blob, 40) & CryptprotectLocalMachine);
    }

    [Fact]
    public void Dpapi_TamperedBlob_Throws()
    {
        var blob = Convert.FromBase64String(dpapi.Protect("S3cret-pw"));
        blob[^1] ^= 1;

        Assert.ThrowsAny<CryptographicException>(() => dpapi.Unprotect(Convert.ToBase64String(blob)));
    }
}
