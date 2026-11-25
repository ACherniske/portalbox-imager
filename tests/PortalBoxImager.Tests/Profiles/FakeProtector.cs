using System.Text;
using PortalBoxImager.Core.Profiles;

namespace PortalBoxImager.Tests.Profiles;

/// <summary>Reversible, visibly different, and counts calls; stands in for DPAPI.</summary>
public sealed class FakeProtector : ISecretProtector
{
    public int Calls { get; private set; }

    public string Protect(string plain)
    {
        Calls++;
        return "fake:" + Convert.ToBase64String(Encoding.UTF8.GetBytes(new string(plain.Reverse().ToArray())));
    }

    public string Unprotect(string protectedBase64)
    {
        Calls++;
        if (!protectedBase64.StartsWith("fake:", StringComparison.Ordinal))
        {
            throw new FormatException("not a fake blob");
        }

        return new string(Encoding.UTF8.GetString(Convert.FromBase64String(protectedBase64[5..])).Reverse().ToArray());
    }
}
