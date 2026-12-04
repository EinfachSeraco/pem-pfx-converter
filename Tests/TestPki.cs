using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace PemPfxConverter.Tests;

/// <summary>
/// Builds a small throw-away PKI (root CA → intermediate CA → server certificate, plus an EC certificate)
/// in a temp folder and writes it in all the formats the converter has to understand.
/// </summary>
public sealed class TestPki : IDisposable
{
    public string Dir { get; } = Directory.CreateTempSubdirectory("pempfx-tests-").FullName;
    public string P(string name) => Path.Combine(Dir, name);

    public const string KeyPassword = "keypw";
    public const string PfxPassword = "pfxpw";

    public TestPki()
    {
        var now = DateTimeOffset.UtcNow;

        using var rootKey = RSA.Create(2048);
        var rootReq = new CertificateRequest("CN=Test Root CA", rootKey, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        rootReq.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
        using var root = rootReq.CreateSelfSigned(now.AddDays(-1), now.AddYears(10));

        using var intKey = RSA.Create(2048);
        var intReq = new CertificateRequest("CN=Test Intermediate CA", intKey, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        intReq.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
        using var intPub = intReq.Create(root, now.AddDays(-1), now.AddYears(5), [1]);
        using var intermediate = intPub.CopyWithPrivateKey(intKey);

        using var leafKey = RSA.Create(2048);
        var leafReq = new CertificateRequest("CN=www.example.test", leafKey, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var leaf = leafReq.Create(intermediate, now.AddDays(-1), now.AddYears(1), [2]);

        using var ecKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        using var ec = new CertificateRequest("CN=ec.example.test", ecKey, HashAlgorithmName.SHA256).CreateSelfSigned(now.AddDays(-1), now.AddYears(1));

        string leafPem = leaf.ExportCertificatePem() + "\n";
        string chainPem = intermediate.ExportCertificatePem() + "\n" + root.ExportCertificatePem() + "\n";

        File.WriteAllText(P("leaf.crt"), leafPem);
        File.WriteAllBytes(P("leaf.der"), leaf.RawData);
        File.WriteAllText(P("chain.crt"), chainPem);
        File.WriteAllText(P("leaf.key"), leafKey.ExportPkcs8PrivateKeyPem());                 // PKCS#8
        File.WriteAllText(P("leaf.pkcs1.key"), leafKey.ExportRSAPrivateKeyPem());            // PKCS#1
        File.WriteAllText(P("leaf.enc.key"), leafKey.ExportEncryptedPkcs8PrivateKeyPem(KeyPassword,
            new PbeParameters(PbeEncryptionAlgorithm.Aes256Cbc, HashAlgorithmName.SHA256, 2048)));
        File.WriteAllText(P("root.key"), rootKey.ExportPkcs8PrivateKeyPem());
        // Key first, then root before leaf: the converter must find the right certificate itself.
        File.WriteAllText(P("combined.pem"), leafKey.ExportPkcs8PrivateKeyPem() + "\n" + root.ExportCertificatePem() + "\n" + leafPem
                                            + intermediate.ExportCertificatePem() + "\n");
        File.WriteAllText(P("ec.crt"), ec.ExportCertificatePem());
        File.WriteAllText(P("ec.key"), ecKey.ExportECPrivateKeyPem());                       // SEC1

        // PFX files as other tools would produce them
        // (CA certificates as public-only copies, so their keys do not end up in the PFX)
        using var leafWithKey = leaf.CopyWithPrivateKey(leafKey);
        using var intOnly = X509CertificateLoader.LoadCertificate(intermediate.RawData);
        using var rootOnly = X509CertificateLoader.LoadCertificate(root.RawData);
        var coll = new X509Certificate2Collection { leafWithKey, intOnly, rootOnly };
        File.WriteAllBytes(P("modern.pfx"), coll.ExportPkcs12(Pkcs12ExportPbeParameters.Pbes2Aes256Sha256, PfxPassword));
        File.WriteAllBytes(P("legacy.pfx"), coll.ExportPkcs12(Pkcs12ExportPbeParameters.Pkcs12TripleDesSha1, PfxPassword));
        File.WriteAllBytes(P("ec.pfx"), ec.ExportPkcs12(Pkcs12ExportPbeParameters.Pbes2Aes256Sha256, PfxPassword)); // already has its key
    }

    public void Dispose()
    {
        try { Directory.Delete(Dir, true); } catch (IOException) { }
    }
}
