using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace PortalBoxImager.Core.Profiles;

/// <summary>
/// The enterprise WiFi CA certificate a box gets as <c>/ca-cert.pem</c>: read from a file the person
/// picks (PEM text, or a binary DER <c>.cer</c> turned into PEM), checked, and described.
/// </summary>
public static class CaCertificate
{
    private const string Label = "CERTIFICATE";

    /// <summary>
    /// The PEM text of a certificate file: PEM is kept as it is (decoding drops a UTF-8 byte order mark);
    /// a single DER certificate becomes PEM.
    /// </summary>
    /// <exception cref="ImagerException">The file is neither.</exception>
    public static string FromFile(byte[] file)
    {
        var text = new UTF8Encoding(false).GetString(file);
        if (IsPem(text))
            return text;

        try
        {
            using var cert = X509CertificateLoader.LoadCertificate(file);
            return cert.ExportCertificatePem() + "\n";
        }
        catch (CryptographicException)
        {
            throw new ImagerException(
                "This file is not a certificate.",
                "Choose the CA certificate file (.pem, .crt or .cer) from the people who run the WiFi.");
        }
    }

    /// <summary>True when the text holds at least one PEM certificate and every certificate in it parses.</summary>
    public static bool IsPem(string? pem)
    {
        if (string.IsNullOrEmpty(pem))
            return false;
        var certs = Load(pem);
        if (certs is null)
            return false;
        foreach (var cert in certs)
            cert.Dispose();
        return true;
    }

    /// <summary>The first certificate's name and end date, as <c>Name, valid until 2030-01-31 (and 1 more)</c>.</summary>
    public static string Describe(string pem)
    {
        var certs = Load(pem) ?? throw new ArgumentException("Not a PEM certificate.", nameof(pem));
        try
        {
            var first = certs[0];
            var name = first.GetNameInfo(X509NameType.SimpleName, forIssuer: false);
            var more = certs.Count > 1 ? $" (and {certs.Count - 1} more)" : "";
            return $"{(name.Length > 0 ? name : first.Subject)}, valid until {first.NotAfter:yyyy-MM-dd}{more}";
        }
        finally
        {
            foreach (var cert in certs)
                cert.Dispose();
        }
    }

    /// <summary>Every certificate block, or null when there is none or one does not parse.</summary>
    private static List<X509Certificate2>? Load(string pem)
    {
        var certs = new List<X509Certificate2>();
        var rest = pem.AsSpan();
        while (PemEncoding.TryFind(rest, out var fields))
        {
            if (rest[fields.Label].SequenceEqual(Label))
            {
                try
                {
                    var der = Convert.FromBase64String(rest[fields.Base64Data].ToString());
                    certs.Add(X509CertificateLoader.LoadCertificate(der));
                }
                catch (Exception e) when (e is CryptographicException or FormatException)
                {
                    foreach (var cert in certs)
                        cert.Dispose();
                    return null;
                }
            }

            rest = rest[fields.Location.End..];
        }

        return certs.Count > 0 ? certs : null;
    }
}
