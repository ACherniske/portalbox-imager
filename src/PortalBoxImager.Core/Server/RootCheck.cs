using System.Security.Cryptography.X509Certificates;

namespace PortalBoxImager.Core.Server;

/// <summary>
/// Whether a server's certificate chain ends at a root a box trusts. A box trusts only the two
/// roots in the firmware's <c>src/certs/github_roots.pem</c> (ISRG Root X1 and USERTrust ECC),
/// shipped here as an embedded copy, and builds its chain only from what the server sends.
/// </summary>
public static class RootCheck
{
    private const string Resource = "github_roots.pem";

    /// <summary>
    /// True when <paramref name="leaf"/> chains through <paramref name="extra"/> (the certificates the
    /// server sent) to one of <paramref name="roots"/>. Nothing is downloaded and revocation is not checked.
    /// </summary>
    public static bool EndsAtTrustedRoot(
        X509Certificate2 leaf, X509Certificate2Collection extra, X509Certificate2Collection roots)
    {
        using var chain = new X509Chain();
        chain.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
        chain.ChainPolicy.CustomTrustStore.AddRange(roots);
        chain.ChainPolicy.ExtraStore.AddRange(extra);
        chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
        chain.ChainPolicy.DisableCertificateDownloads = true;
        try
        {
            return chain.Build(leaf);
        }
        finally
        {
            foreach (var element in chain.ChainElements)
                element.Certificate.Dispose();
        }
    }

    /// <summary>The two roots every box trusts, read from the embedded copy of the firmware's file.</summary>
    public static X509Certificate2Collection EmbeddedRoots()
    {
        using var stream = typeof(RootCheck).Assembly.GetManifestResourceStream(Resource)
            ?? throw new InvalidOperationException($"The embedded resource {Resource} is missing.");
        using var reader = new StreamReader(stream);
        var roots = new X509Certificate2Collection();
        roots.ImportFromPem(reader.ReadToEnd());
        return roots;
    }
}
