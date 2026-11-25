using System.Security.Cryptography;
using System.Text;

namespace PortalBoxImager.Core.Profiles;

/// <summary>Windows DPAPI, <c>CurrentUser</c> scope: only this Windows account can decrypt.</summary>
public sealed class DpapiProtector : ISecretProtector
{
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("PortalBoxImager.v1");

    public string Protect(string plain) => Convert.ToBase64String(
        ProtectedData.Protect(Encoding.UTF8.GetBytes(plain), Entropy, DataProtectionScope.CurrentUser));

    public string Unprotect(string protectedBase64) => Encoding.UTF8.GetString(
        ProtectedData.Unprotect(Convert.FromBase64String(protectedBase64), Entropy, DataProtectionScope.CurrentUser));
}
