using System.Security.Cryptography.X509Certificates;
using PortalBoxImager.Core.Server;

namespace PortalBoxImager.Tests.Server;

public sealed class RootCheckTests
{
    [Fact]
    public void RootCheck_ChainToGivenRoot_True()
    {
        using var root = TestCerts.Root("Test Root");
        using var intermediate = TestCerts.Issue(root, "Test Intermediate", isCa: true);
        using var leaf = TestCerts.Issue(intermediate, "portal.example.edu", isCa: false);

        Assert.True(RootCheck.EndsAtTrustedRoot(leaf, [intermediate], [root]));
    }

    [Fact]
    public void RootCheck_OtherRoot_False()
    {
        using var root = TestCerts.Root("Test Root");
        using var other = TestCerts.Root("Other Root");
        using var intermediate = TestCerts.Issue(root, "Test Intermediate", isCa: true);
        using var leaf = TestCerts.Issue(intermediate, "portal.example.edu", isCa: false);

        Assert.False(RootCheck.EndsAtTrustedRoot(leaf, [intermediate], [other]));
    }

    [Fact]
    public void RootCheck_IntermediateNotSent_False()
    {
        // The box only has what the server sends: a missing intermediate is never fetched.
        using var root = TestCerts.Root("Test Root");
        using var intermediate = TestCerts.Issue(root, "Test Intermediate", isCa: true);
        using var leaf = TestCerts.Issue(intermediate, "portal.example.edu", isCa: false);

        Assert.False(RootCheck.EndsAtTrustedRoot(leaf, [], [root]));
    }

    [Fact]
    public void RootCheck_SelfSignedLeaf_False()
    {
        using var root = TestCerts.Root("Test Root");
        using var self = TestCerts.Root("portal.example.edu");

        Assert.False(RootCheck.EndsAtTrustedRoot(self, [], [root]));
    }

    [Fact]
    public void EmbeddedRoots_AreIsrgX1AndUserTrustEcc()
    {
        var roots = RootCheck.EmbeddedRoots();

        Assert.Equal(2, roots.Count);
        Assert.Contains(roots, c => c.Subject.Contains("ISRG Root X1", StringComparison.Ordinal));
        Assert.Contains(roots, c => c.Subject.Contains("USERTrust ECC", StringComparison.Ordinal));
    }

    [Fact]
    public void EmbeddedRoots_MatchTheFirmwaresFile()
    {
        // Copied from portalbox-firmware v0.2.0 src/certs/github_roots.pem; these are the roots every box trusts.
        var thumbprints = RootCheck.EmbeddedRoots().Select(c => c.GetCertHashString(System.Security.Cryptography.HashAlgorithmName.SHA256)).Order();

        Assert.Equal(
            [
                "4FF460D54B9C86DABFBCFC5712E0400D2BED3FBC4D4FBDAA86E06ADCD2A9AD7A",
                "96BCEC06264976F37460779ACF28C5A7CFE8A3C0AAE11A8FFCEE05C0BDDF08C6",
            ],
            thumbprints);
    }
}
