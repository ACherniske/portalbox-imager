using System.Security.Cryptography;
using System.Text;

namespace PortalBoxImager.Core.Bundles;

/// <summary>Git blob hashes, as <c>git hash-object</c> and the firmware compute them.</summary>
public static class GitBlob
{
    /// <summary>SHA-1 over <c>"blob {length}\0"</c> followed by the bytes, as 40 lowercase hex.</summary>
    public static string Sha(ReadOnlySpan<byte> data)
    {
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA1);
        sha.AppendData(Encoding.ASCII.GetBytes($"blob {data.Length}\0"));
        sha.AppendData(data);
        return Convert.ToHexStringLower(sha.GetHashAndReset());
    }
}
