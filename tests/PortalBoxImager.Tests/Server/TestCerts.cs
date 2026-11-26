using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace PortalBoxImager.Tests.Server;

/// <summary>Builds throwaway ECDSA certificates: a self-signed root and certificates issued under it.</summary>
public static class TestCerts
{
    public static X509Certificate2 Root(string name)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = Request(name, key, isCa: true);
        return request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(5));
    }

    /// <summary>A certificate for <paramref name="name"/> signed by <paramref name="issuer"/> (which must hold its private key).</summary>
    public static X509Certificate2 Issue(X509Certificate2 issuer, string name, bool isCa)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = Request(name, key, isCa);
        var serial = RandomNumberGenerator.GetBytes(8);
        using var signer = issuer.GetECDsaPrivateKey()!;
        var notAfter = DateTimeOffset.UtcNow.AddYears(isCa ? 4 : 1);
        using var cert = request.Create(issuer.SubjectName, X509SignatureGenerator.CreateForECDsa(signer), DateTimeOffset.UtcNow.AddDays(-1), notAfter, serial);
        return cert.CopyWithPrivateKey(key);
    }

    private static CertificateRequest Request(string name, ECDsa key, bool isCa)
    {
        var request = new CertificateRequest($"CN={name}", key, HashAlgorithmName.SHA256);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(isCa, false, 0, true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(
            isCa ? X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign : X509KeyUsageFlags.DigitalSignature, true));
        request.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(request.PublicKey, false));
        return request;
    }
}
