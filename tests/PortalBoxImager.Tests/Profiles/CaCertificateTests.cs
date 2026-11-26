using System.Text;
using PortalBoxImager.Core;
using PortalBoxImager.Core.Profiles;
using PortalBoxImager.Tests.Server;

namespace PortalBoxImager.Tests.Profiles;

public sealed class CaCertificateTests
{
    [Fact]
    public void FromFile_PemText_KeptAsIs()
    {
        using var cert = TestCerts.Root("Example Campus CA");
        var pem = cert.ExportCertificatePem() + "\n";

        Assert.Equal(pem, CaCertificate.FromFile(Encoding.UTF8.GetBytes(pem)));
    }

    [Fact]
    public void FromFile_PemWithByteOrderMark_DropsTheMark()
    {
        using var cert = TestCerts.Root("Example Campus CA");
        var pem = cert.ExportCertificatePem() + "\n";

        Assert.Equal(pem, CaCertificate.FromFile([.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(pem)]));
    }

    [Fact]
    public void FromFile_Der_BecomesPem()
    {
        using var cert = TestCerts.Root("Example Campus CA");

        var pem = CaCertificate.FromFile(cert.RawData);

        Assert.Equal(cert.ExportCertificatePem() + "\n", pem);
        Assert.True(CaCertificate.IsPem(pem));
    }

    [Fact]
    public void FromFile_NotACertificate_Throws()
    {
        var e = Assert.Throws<ImagerException>(() => CaCertificate.FromFile(Encoding.UTF8.GetBytes("hello")));

        Assert.Equal("This file is not a certificate.", e.Message);
        Assert.Equal("Choose the CA certificate file (.pem, .crt or .cer) from the people who run the WiFi.", e.NextAction);
    }

    [Fact]
    public void IsPem_TwoCertificates_True()
    {
        using var a = TestCerts.Root("A");
        using var b = TestCerts.Root("B");

        Assert.True(CaCertificate.IsPem(a.ExportCertificatePem() + "\n" + b.ExportCertificatePem()));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("-----BEGIN CERTIFICATE-----\nMIIB\n-----END CERTIFICATE-----\n")]
    [InlineData("-----BEGIN PUBLIC KEY-----\nMIIB\n-----END PUBLIC KEY-----\n")]
    public void IsPem_NotAPemCertificate_False(string? text) => Assert.False(CaCertificate.IsPem(text));

    [Fact]
    public void IsPem_OneGoodOneBroken_False()
    {
        using var a = TestCerts.Root("A");

        Assert.False(CaCertificate.IsPem(a.ExportCertificatePem() + "\n-----BEGIN CERTIFICATE-----\nMIIB\n-----END CERTIFICATE-----\n"));
    }

    [Fact]
    public void Describe_NamesTheFirstCertificateAndItsEnd()
    {
        using var a = TestCerts.Root("Example Campus CA");
        using var b = TestCerts.Root("B");

        Assert.Equal($"Example Campus CA, valid until {a.NotAfter:yyyy-MM-dd}", CaCertificate.Describe(a.ExportCertificatePem()));
        Assert.Equal(
            $"Example Campus CA, valid until {a.NotAfter:yyyy-MM-dd} (and 1 more)",
            CaCertificate.Describe(a.ExportCertificatePem() + "\n" + b.ExportCertificatePem()));
    }
}
